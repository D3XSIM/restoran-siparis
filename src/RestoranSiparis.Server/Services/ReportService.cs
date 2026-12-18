using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;

namespace RestoranSiparis.Server.Services;

public record ProductSalesDto(string Name, int Quantity, long Amount);
public record CancelledItemDto(
    int Id, string TableName, string ProductName, int Quantity, long Amount, string Reason, string CancelledBy, long CancelledAt);

/// <param name="Discount">O gün kapanan hesaplardaki toplam indirim.</param>
/// <param name="Voided">O gün geri alınan ödemeler; nakit ve kart tutarlarına dahil değildir.</param>
/// <param name="OpenCount">Yalnızca bugünün raporunda dolar: henüz kapanmamış hesaplar.</param>
/// <param name="Products">O gün kapanan hesaplardaki ürünler, indirimden önceki tutarlarıyla.</param>
public record DailyReportDto(
    DateOnly Date, DateOnly Today, long Cash, long Card, int OrderCount, long Discount, long Voided,
    int OpenCount, long OpenAmount, List<ProductSalesDto> Products, List<CancelledItemDto> Cancelled);

public class ReportService(AppDb db, TimeProvider time)
{
    /// <summary>Gece yarısından sonra süren satışlar önceki güne yazılsın diye gün bu saatte başlar.</summary>
    public const int DayStartsAtHour = 5;

    public async Task<DailyReportDto> GetDailyAsync(DateOnly? date)
    {
        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime.AddHours(-DayStartsAtHour));
        var day = date ?? today;
        long from = StartOf(day), to = StartOf(day.AddDays(1));

        var payments = await db.Payments.AsNoTracking()
            .Where(p => (p.CreatedAt >= from && p.CreatedAt < to) || (p.VoidedAt >= from && p.VoidedAt < to)).ToListAsync();
        var received = payments.Where(p => p.VoidedAt is null).ToLookup(p => p.Method, p => p.Amount);

        var closed = await db.Orders.AsNoTracking().Include(o => o.Items)
            .Where(o => !o.IsOpen && o.ClosedAt >= from && o.ClosedAt < to).ToListAsync();
        // Bütün ürünleri iptal edilen hesap satış sayılmaz.
        var sales = closed.Where(o => o.Items.Any(i => i.Status != ItemStatus.Cancelled)).ToList();
        var products = sales.SelectMany(o => o.Items).Where(i => i.Status != ItemStatus.Cancelled)
            .GroupBy(i => i.ProductId)
            .Select(g => new ProductSalesDto(g.MaxBy(i => i.Id)!.ProductName, g.Sum(i => i.Quantity), g.Sum(i => i.UnitPrice * i.Quantity)))
            .OrderByDescending(p => p.Quantity).ThenByDescending(p => p.Amount).ToList();

        var cancelled = await db.OrderItems.AsNoTracking()
            .Where(i => i.Status == ItemStatus.Cancelled && i.StatusChangedAt >= from && i.StatusChangedAt < to)
            .OrderByDescending(i => i.StatusChangedAt)
            .Select(i => new CancelledItemDto(i.Id, i.Order.TableName, i.ProductName, i.Quantity, i.UnitPrice * i.Quantity,
                i.CancelReason ?? "", i.CancelledBy ?? "", i.StatusChangedAt)).ToListAsync();

        var open = day != today ? [] : await db.Orders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Items).Include(o => o.Payments).Where(o => o.IsOpen).ToListAsync();

        return new(day, today, received[PaymentMethod.Cash].Sum(), received[PaymentMethod.Card].Sum(),
            sales.Count, sales.Sum(o => OrderMath.Calculate(o).Discount),
            payments.Where(p => p.VoidedAt >= from && p.VoidedAt < to).Sum(p => p.Amount),
            open.Count, open.Sum(o => OrderMath.Calculate(o).Remaining), products, cancelled);
    }

    private long StartOf(DateOnly day)
    {
        var local = day.ToDateTime(new TimeOnly(DayStartsAtHour, 0));
        return new DateTimeOffset(local, time.LocalTimeZone.GetUtcOffset(local)).ToUnixTimeMilliseconds();
    }
}
