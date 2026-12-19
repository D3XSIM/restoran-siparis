using System.Net;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class MergeTests
{
    private static Task<OrderDto> Merge(TestRestaurant r, OrderDto from, OrderDto into) =>
        r.Till.PostOk<OrderDto>($"/api/orders/{from.Id}/merge", new MergeRequest(into.Id));

    [Fact]
    public async Task Items_payments_and_kitchen_tickets_move_to_the_other_table()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var soup = await r.AddProductAsync("Çorba", 10000, stock: 10);
        var tables = await r.TablesAsync();
        var first = await r.OrderAsync(tables[0].Id, (soup, 3));
        r.Time.Advance(TimeSpan.FromMinutes(10));
        var second = await r.OrderAsync(tables[1].Id, (soup, 2));
        await r.PayAsync(first.Id, 5000);

        var merged = await waiter.PostOk<OrderDto>($"/api/orders/{first.Id}/merge", new MergeRequest(second.Id));

        Assert.Equal((second.Id, tables[1].Name, first.OpenedAt), (merged.Id, merged.TableName, merged.OpenedAt));
        Assert.Equal((50000L, 5000L, 45000L), (merged.Total, merged.Paid, merged.Remaining));
        Assert.Equal(2, merged.Items.Count);
        var after = await r.TablesAsync();
        Assert.Null(after[0].Order);
        Assert.Equal(45000, after[1].Order!.Remaining);
        var tickets = await r.KitchenAsync();
        Assert.Equal(2, tickets.Count);
        Assert.All(tickets, t => Assert.Equal(tables[1].Name, t.TableName));
        Assert.Equal(5, (await r.ProductAsync("Çorba")).Stock);

        // Rapor iki masayı tek satış sayar, para iki kez yazılmaz.
        Assert.False((await r.PayAsync(merged.Id, 45000, PaymentMethod.Card)).IsOpen);
        var report = await r.Till.GetOk<ReportDto>("/api/admin/reports?period=day");
        Assert.Equal((1, 5000L, 45000L, 0), (report.OrderCount, report.Cash, report.Card, report.OpenCount));
        Assert.Equal(5, Assert.Single(report.Products).Quantity);

        // Boşalan masaya yeniden hesap açılabilir.
        Assert.NotEqual(first.Id, (await r.OrderAsync(tables[0].Id, (soup, 1))).Id);
    }

    [Theory]
    [InlineData(10, 0, 0, 0)]
    [InlineData(0, 0, 10, 0)]
    [InlineData(10, 0, 33, 0)]
    [InlineData(0, 2500, 15, 0)]
    [InlineData(100, 0, 0, 1234)]
    [InlineData(0, 0, 0, 0)]
    public async Task Discounts_stay_exactly_as_they_were_given(int percent1, long amount1, int percent2, long amount2)
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3335);
        var tables = await r.TablesAsync();
        var first = await r.OrderAsync(tables[0].Id, (tea, 1));
        var second = await r.OrderAsync(tables[1].Id, (tea, 3));
        first = await r.Till.PostOk<OrderDto>($"/api/orders/{first.Id}/discount", new DiscountRequest(percent1, amount1));
        second = await r.Till.PostOk<OrderDto>($"/api/orders/{second.Id}/discount", new DiscountRequest(percent2, amount2));

        var merged = await Merge(r, first, second);

        Assert.Equal(first.Discount + second.Discount, merged.Discount);
        Assert.Equal(first.Remaining + second.Remaining, merged.Remaining);
    }

    [Fact]
    public async Task Resending_an_order_after_the_merge_does_not_duplicate_it()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var tables = await r.TablesAsync();
        var request = TestRestaurant.Items((tea, 1));
        var first = await r.Till.PostOk<OrderDto>($"/api/tables/{tables[0].Id}/items", request);
        var second = await r.OrderAsync(tables[1].Id, (tea, 1));
        await Merge(r, first, second);

        var again = await r.Till.PostOk<OrderDto>($"/api/tables/{tables[0].Id}/items", request);

        Assert.Equal((second.Id, 6000L), (again.Id, again.Total));
        Assert.Null((await r.TablesAsync())[0].Order);
    }

    [Fact]
    public async Task Only_two_different_open_table_bills_can_be_merged()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var kitchen = await r.PairAsync(DeviceRole.Kitchen);
        var tea = await r.AddProductAsync("Çay", 3000);
        var tables = await r.TablesAsync();
        var open = await r.OrderAsync(tables[0].Id, (tea, 1));
        var closed = await r.OrderAsync(tables[1].Id, (tea, 1));
        await r.PayAsync(closed.Id, 3000);
        var items = TestRestaurant.Items((tea, 1));
        var takeaway = await r.Till.PostOk<OrderDto>("/api/takeaway", new NewTakeawayRequest(items.SubmissionId, items.Items, new("Ali", null, null)));
        var url = $"/api/orders/{open.Id}/merge";

        await r.Till.Post(url, new MergeRequest(open.Id)).ShouldFail(HttpStatusCode.BadRequest);
        await r.Till.Post(url, new MergeRequest(closed.Id)).ShouldFail(HttpStatusCode.Conflict, "kapatılmış");
        await r.Till.Post(url, new MergeRequest(takeaway.Id)).ShouldFail(HttpStatusCode.Conflict, "masa");
        await r.Till.Post($"/api/orders/{takeaway.Id}/merge", new MergeRequest(open.Id)).ShouldFail(HttpStatusCode.Conflict, "masa");
        await r.Till.Post(url, new MergeRequest(9999)).ShouldFail(HttpStatusCode.NotFound);
        await kitchen.Post(url, new MergeRequest(closed.Id)).ShouldFail(HttpStatusCode.Forbidden);
        Assert.Equal(3000, (await r.TablesAsync())[0].Order!.Remaining);
    }

    [Fact]
    public async Task Two_waiters_merging_in_opposite_directions_lose_nothing()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var tables = await r.TablesAsync();
        var first = await r.OrderAsync(tables[0].Id, (tea, 1));
        var second = await r.OrderAsync(tables[1].Id, (tea, 2));

        var results = await Task.WhenAll(
            r.Till.Post($"/api/orders/{first.Id}/merge", new MergeRequest(second.Id)),
            r.Till.Post($"/api/orders/{second.Id}/merge", new MergeRequest(first.Id)));

        Assert.Single(results, x => x.IsSuccessStatusCode);
        Assert.Equal(9000, Assert.Single(await r.TablesAsync(), t => t.Order is not null).Order!.Total);
    }
}
