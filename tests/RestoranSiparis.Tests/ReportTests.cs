using System.Net;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Security;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class ReportTests
{
    private static Task<DailyReportDto> ReportAsync(TestRestaurant r, DateOnly? date = null) =>
        r.Till.GetOk<DailyReportDto>("/api/admin/reports/daily" + (date is null ? "" : $"?date={date:yyyy-MM-dd}"));

    /// <summary>Saati ileri alır; admin oturumu bu sırada dolduğu için yeniden girilir.</summary>
    private static async Task AdvanceToAsync(TestRestaurant r, int hour, int minute)
    {
        var now = r.Time.GetLocalNow().DateTime;
        var target = now.Date.AddDays(1).AddHours(hour).AddMinutes(minute);
        r.Time.Advance(target - now);
        await r.LoginAsync();
    }

    [Fact]
    public async Task Report_adds_up_payments_discounts_products_and_cancellations()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var kebab = await r.AddProductAsync("Kebap", 40000);
        var tea = await r.AddProductAsync("Çay", 3000, kitchen: false);
        var tables = await r.TablesAsync();

        var first = await r.OrderAsync(tables[0].Id, (kebab, 2), (tea, 4));
        await r.Till.PostOk($"/api/items/{first.Items.Single(i => i.ProductName == "Çay").Id}/cancel", new CancelItemRequest(1, "Yanlış girildi"));
        first = await r.Till.PostOk<OrderDto>($"/api/orders/{first.Id}/discount", new DiscountRequest(10, 0));
        Assert.Equal(80100, first.Total);
        await r.PayAsync(first.Id, 50000);
        await r.PayAsync(first.Id, 30100, PaymentMethod.Card);

        var takeaway = await r.Till.PostOk<OrderDto>("/api/takeaway",
            new NewTakeawayRequest(Guid.NewGuid(), [new(tea.Id, 2, null)], new("Ayşe", "", "")));
        await r.PayAsync(takeaway.Id, 6000);

        var open = await r.OrderAsync(tables[1].Id, (kebab, 1));
        var mistake = (await r.PayAsync(open.Id, 10000)).Payments.Single();
        await r.Till.PostOk($"/api/payments/{mistake.Id}/void");

        var report = await ReportAsync(r);
        Assert.Equal((56000L, 30100L, 2, 8900L, 10000L), (report.Cash, report.Card, report.OrderCount, report.Discount, report.Voided));
        Assert.Equal((1, 40000L), (report.OpenCount, report.OpenAmount));
        Assert.Equal([new("Çay", 5, 15000), new("Kebap", 2, 80000)], report.Products);
        // Her hesap kapandığında tahsilat, ürün toplamından indirim düşülmüş hâline eşittir.
        Assert.Equal(report.Products.Sum(p => p.Amount) - report.Discount, report.Cash + report.Card);
        var cancelled = Assert.Single(report.Cancelled);
        Assert.Equal((tables[0].Name, "Çay", 1, 3000L, "Yanlış girildi"),
            (cancelled.TableName, cancelled.ProductName, cancelled.Quantity, cancelled.Amount, cancelled.Reason));
        Assert.NotEqual("", cancelled.CancelledBy);
    }

    [Fact]
    public async Task Sales_after_midnight_belong_to_the_previous_day()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000, kitchen: false);
        var table = (await r.TablesAsync())[0].Id;

        await AdvanceToAsync(r, 20, 0);
        var day = (await ReportAsync(r)).Today;
        await r.PayAsync((await r.OrderAsync(table, (tea, 1))).Id, 3000);
        await AdvanceToAsync(r, 4, 59);
        await r.PayAsync((await r.OrderAsync(table, (tea, 2))).Id, 6000);
        Assert.Equal((day, 9000L, 2), await Summary(r, null));

        await AdvanceToAsync(r, 5, 0);
        // AdvanceToAsync bir sonraki güne geçtiği için aradaki gün boştur.
        Assert.Equal((day.AddDays(2), 0L, 0), await Summary(r, null));
        Assert.Equal((day.AddDays(1), 0L, 0), await Summary(r, day.AddDays(1)));
        Assert.Equal((day, 9000L, 2), await Summary(r, day));
    }

    private static async Task<(DateOnly, long, int)> Summary(TestRestaurant r, DateOnly? date)
    {
        var report = await ReportAsync(r, date);
        return (report.Date, report.Cash, report.OrderCount);
    }

    [Fact]
    public async Task Fully_cancelled_bill_is_not_a_sale_and_past_days_have_no_open_bills()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var tables = await r.TablesAsync();
        var order = await r.OrderAsync(tables[0].Id, (tea, 1));
        await r.Till.PostOk($"/api/items/{order.Items[0].Id}/cancel", new CancelItemRequest(1, null));
        await r.OrderAsync(tables[1].Id, (tea, 1));

        var report = await ReportAsync(r);
        Assert.Equal((0, 1, 1), (report.OrderCount, report.Cancelled.Count, report.OpenCount));
        Assert.Empty(report.Products);
        Assert.Equal(0, (await ReportAsync(r, report.Today.AddDays(-1))).OpenCount);
    }

    [Fact]
    public async Task Report_needs_the_admin_password()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        await waiter.GetAsync("/api/admin/reports/daily").ShouldFail(HttpStatusCode.Forbidden);
        await r.Till.PostOk("/api/admin/logout");
        await r.Till.GetAsync("/api/admin/reports/daily").ShouldFail((HttpStatusCode)Access.AdminRequiredStatus);
    }
}
