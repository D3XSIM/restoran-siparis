using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

public enum ReportPeriod { Day, Week, Month }

/// <summary>Bir ürünün veya garsonun satışı, indirimden önceki tutarıyla.</summary>
public record SalesDto(string Name, int Quantity, long Amount);
public record DaySalesDto(DateOnly Date, long Cash, long Card, int OrderCount);
public record CancelledItemDto(
    int Id, string TableName, string ProductName, int Quantity, long Amount, string Reason, string CancelledBy, long CancelledAt);

/// <param name="From">Dönemin ilk günü.</param>
/// <param name="To">Dönemin son günü (dahil).</param>
/// <param name="Discount">Dönemde kapanan hesaplardaki toplam indirim.</param>
/// <param name="Voided">Dönemde geri alınan ödemeler; nakit ve kart tutarlarına dahil değildir.</param>
/// <param name="OpenCount">Yalnızca bugünü içeren dönemde dolar: henüz kapanmamış hesaplar.</param>
/// <param name="Days">Dönemin bugüne kadarki günleri; tek günlük raporda boştur.</param>
/// <param name="Products">Dönemde kapanan hesaplardaki ürünler.</param>
/// <param name="Waiters">Aynı ürünler, siparişi giren kişiye göre.</param>
public record ReportDto(
    ReportPeriod Period, DateOnly From, DateOnly To, DateOnly Today, long Cash, long Card, int OrderCount, long Discount, long Voided,
    int OpenCount, long OpenAmount, List<DaySalesDto> Days, List<SalesDto> Products, List<SalesDto> Waiters, List<CancelledItemDto> Cancelled);

public class ReportService(AppDb db, TimeProvider time)
{
    /// <summary>Gece yarısından sonra süren satışlar önceki güne yazılsın diye gün bu saatte başlar.</summary>
    public const int DayStartsAtHour = 5;

    public async Task<ReportDto> GetAsync(ReportPeriod period, DateOnly? date)
    {
        if (!Enum.IsDefined(period)) throw AppException.BadRequest("Rapor dönemi geçerli değil.");
        if (date is { Year: < 2000 or > 2100 }) throw AppException.BadRequest("Tarih geçerli değil.");
        var today = DayOf(time.GetUtcNow().ToUnixTimeMilliseconds());
        var (first, next) = Span(period, date ?? today);
        long from = StartOf(first), to = StartOf(next);

        var payments = await db.Payments.AsNoTracking()
            .Where(p => (p.CreatedAt >= from && p.CreatedAt < to) || (p.VoidedAt >= from && p.VoidedAt < to)).ToListAsync();
        var received = payments.Where(p => p.VoidedAt is null).ToList();

        var closed = await db.Orders.AsNoTracking().Include(o => o.Items)
            .Where(o => !o.IsOpen && o.ClosedAt >= from && o.ClosedAt < to).ToListAsync();
        // Bütün ürünleri iptal edilen hesap satış sayılmaz.
        var sales = closed.Where(o => o.Items.Any(i => i.Status != ItemStatus.Cancelled)).ToList();
        var sold = sales.SelectMany(o => o.Items).Where(i => i.Status != ItemStatus.Cancelled).ToList();

        var cancelled = await db.OrderItems.AsNoTracking()
            .Where(i => i.Status == ItemStatus.Cancelled && i.StatusChangedAt >= from && i.StatusChangedAt < to)
            .OrderByDescending(i => i.StatusChangedAt)
            .Select(i => new CancelledItemDto(i.Id, i.Order.TableName, i.ProductName, i.Quantity, i.UnitPrice * i.Quantity,
                i.CancelReason ?? "", i.CancelledBy ?? "", i.StatusChangedAt)).ToListAsync();

        var open = today < first || today >= next ? [] : await db.Orders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Items).Include(o => o.Payments).Where(o => o.IsOpen).ToListAsync();

        return new(period, first, next.AddDays(-1), today, Sum(received, PaymentMethod.Cash), Sum(received, PaymentMethod.Card),
            sales.Count, sales.Sum(o => OrderMath.Calculate(o).Discount),
            payments.Where(p => p.VoidedAt >= from && p.VoidedAt < to).Sum(p => p.Amount),
            open.Count, open.Sum(o => OrderMath.Calculate(o).Remaining),
            period == ReportPeriod.Day ? [] : ByDay(first, next, today, received, sales),
            [.. sold.GroupBy(i => i.ProductId).Select(g => Total(g.MaxBy(i => i.Id)!.ProductName, g))
                .OrderByDescending(p => p.Quantity).ThenByDescending(p => p.Amount)],
            [.. sold.GroupBy(i => i.CreatedBy).Select(g => Total(g.Key, g)).OrderByDescending(w => w.Amount)],
            cancelled);
    }

    public async Task<byte[]> GetExcelAsync(ReportPeriod period, DateOnly? date)
    {
        var report = await GetAsync(period, date);
        return ReportExcel.Create(report, await db.GetBusinessAsync(), time.LocalTimeZone);
    }

    private List<DaySalesDto> ByDay(DateOnly first, DateOnly next, DateOnly today, List<Payment> received, List<Order> sales)
    {
        var payments = received.ToLookup(p => DayOf(p.CreatedAt));
        var orders = sales.ToLookup(o => DayOf(o.ClosedAt!.Value));
        var days = new List<DaySalesDto>();
        for (var day = first; day < next && day <= today; day = day.AddDays(1))
            days.Add(new(day, Sum(payments[day], PaymentMethod.Cash), Sum(payments[day], PaymentMethod.Card), orders[day].Count()));
        return days;
    }

    private static long Sum(IEnumerable<Payment> payments, PaymentMethod method) => payments.Where(p => p.Method == method).Sum(p => p.Amount);

    private static SalesDto Total(string name, IEnumerable<OrderItem> items) =>
        new(name, items.Sum(i => i.Quantity), items.Sum(i => i.UnitPrice * i.Quantity));

    /// <returns>Dönemin ilk günü ve bittiği günün ertesi. Hafta pazartesi başlar.</returns>
    private static (DateOnly First, DateOnly Next) Span(ReportPeriod period, DateOnly day)
    {
        switch (period)
        {
            case ReportPeriod.Week:
                var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
                return (monday, monday.AddDays(7));
            case ReportPeriod.Month:
                var first = new DateOnly(day.Year, day.Month, 1);
                return (first, first.AddMonths(1));
            default:
                return (day, day.AddDays(1));
        }
    }

    private DateOnly DayOf(long moment) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(moment), time.LocalTimeZone)
            .DateTime.AddHours(-DayStartsAtHour));

    private long StartOf(DateOnly day)
    {
        var local = day.ToDateTime(new TimeOnly(DayStartsAtHour, 0));
        return new DateTimeOffset(local, time.LocalTimeZone.GetUtcOffset(local)).ToUnixTimeMilliseconds();
    }
}
