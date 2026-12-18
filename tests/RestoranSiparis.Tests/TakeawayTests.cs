using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class TakeawayTests
{
    private static readonly CustomerDto Ayse = new("Ayşe", "0555 000 00 00", "Deneme Sokak 1");

    private static NewTakeawayRequest New(CustomerDto? customer, params (ProductDto Product, int Quantity)[] lines)
    {
        var items = TestRestaurant.Items(lines);
        return new(items.SubmissionId, items.Items, customer);
    }

    private static Task<List<TakeawayDto>> OpenOnes(TestRestaurant r) => r.Till.GetOk<List<TakeawayDto>>("/api/takeaway");

    [Fact]
    public async Task Delivery_is_cooked_delivered_and_then_paid()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var kebab = await r.AddProductAsync("Kebap", 40000, stock: 5);

        var order = await waiter.PostOk<OrderDto>("/api/takeaway", New(Ayse, (kebab, 2)));
        Assert.Equal((null, "Paket: Ayşe", Ayse, 80000L), (order.TableId, order.TableName, order.Customer, order.Total));
        Assert.Equal(3, (await r.ProductAsync("Kebap")).Stock);
        Assert.All(await r.TablesAsync(), t => Assert.Null(t.Order));
        Assert.Equal("Paket: Ayşe", Assert.Single(await OpenOnes(r)).Name);

        var ticket = Assert.Single(await r.KitchenAsync());
        Assert.Equal("Paket: Ayşe", ticket.TableName);
        await r.Till.PostOk("/api/items/status", new ItemStatusRequest([ticket.Items[0].Id], ItemStatus.Ready));
        Assert.Equal(2, Assert.Single(await OpenOnes(r)).Order.ReadyCount);

        // Kurye parayı sonra getirir; teslim edilen ama ödenmeyen sipariş listede kalır.
        await waiter.PostOk("/api/items/status", new ItemStatusRequest([ticket.Items[0].Id], ItemStatus.Served));
        Assert.Equal(80000, Assert.Single(await OpenOnes(r)).Order.Remaining);
        Assert.False((await r.PayAsync(order.Id, 80000)).IsOpen);
        Assert.Empty(await OpenOnes(r));
        Assert.Equal("", await waiter.GetStringAsync($"/api/takeaway/{order.Id}"));
    }

    [Fact]
    public async Task Prepaid_pickup_stays_open_until_it_is_handed_over()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var toast = await r.AddProductAsync("Tost", 10000);
        var order = await r.Till.PostOk<OrderDto>("/api/takeaway", New(new("Ali", null, " "), (toast, 1)));
        Assert.Equal("Gel-al: Ali", order.TableName);

        order = await r.PayAsync(order.Id, 10000);
        Assert.Equal((true, 0L), (order.IsOpen, order.Remaining));

        int[] ids = [order.Items[0].Id];
        await r.Till.PostOk("/api/items/status", new ItemStatusRequest([.. ids], ItemStatus.Ready));
        Assert.Equal(1, Assert.Single(await OpenOnes(r)).Order.ReadyCount);
        await waiter.PostOk("/api/items/status", new ItemStatusRequest([.. ids], ItemStatus.Served));
        Assert.Empty(await OpenOnes(r));
    }

    [Fact]
    public async Task Till_can_hand_over_a_paid_order_without_a_kitchen_screen()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var toast = await r.AddProductAsync("Tost", 10000);
        var order = await r.Till.PostOk<OrderDto>("/api/takeaway", New(Ayse, (toast, 1)));
        await r.Till.Post($"/api/orders/{order.Id}/close").ShouldFail(HttpStatusCode.Conflict);
        await r.PayAsync(order.Id, 10000);

        Assert.False((await r.Till.PostOk<OrderDto>($"/api/orders/{order.Id}/close")).IsOpen);
        Assert.Empty(await r.KitchenAsync());
    }

    [Fact]
    public async Task Drinks_only_order_closes_as_soon_as_it_is_paid()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var water = await r.AddProductAsync("Su", 2000, kitchen: false);
        var order = await r.Till.PostOk<OrderDto>("/api/takeaway", New(Ayse, (water, 1)));
        Assert.False((await r.PayAsync(order.Id, 2000)).IsOpen);
    }

    [Fact]
    public async Task Several_orders_stay_separate_and_retry_does_not_duplicate()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 5000);
        var request = New(Ayse, (soup, 1));
        var first = await r.Till.PostOk<OrderDto>("/api/takeaway", request);
        var retry = await r.Till.PostOk<OrderDto>("/api/takeaway", request);
        var second = await r.Till.PostOk<OrderDto>("/api/takeaway", New(Ayse, (soup, 1)));
        Assert.Equal(first.Id, retry.Id);
        Assert.NotEqual(first.Id, second.Id);

        first = await r.Till.PostOk<OrderDto>($"/api/takeaway/{first.Id}/items", TestRestaurant.Items((soup, 2)));
        Assert.Equal(15000, first.Total);
        Assert.Equal([15000, 5000], (await OpenOnes(r)).Select(t => t.Order.Total));
    }

    [Fact]
    public async Task Customer_is_required_and_can_be_corrected()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 5000, stock: 1);
        await r.Till.Post("/api/takeaway", New(null, (soup, 1))).ShouldFail(HttpStatusCode.BadRequest, "Müşteri adı");
        await r.Till.Post("/api/takeaway", New(new(" ", "1", "2"), (soup, 1))).ShouldFail(HttpStatusCode.BadRequest, "Müşteri adı");
        Assert.Empty(await OpenOnes(r));
        Assert.Equal(1, (await r.ProductAsync("Çorba")).Stock);

        var order = await r.Till.PostOk<OrderDto>("/api/takeaway", New(Ayse, (soup, 1)));
        (await r.Till.PutAsJsonAsync($"/api/takeaway/{order.Id}/customer", new CustomerDto("Fatma", "", ""), TestRestaurant.Json)).EnsureSuccessStatusCode();
        Assert.Equal("Gel-al: Fatma", Assert.Single(await OpenOnes(r)).Name);
        Assert.Equal("Gel-al: Fatma", Assert.Single(await r.KitchenAsync()).TableName);
    }

    [Fact]
    public async Task Table_and_takeaway_orders_do_not_mix_and_kitchen_sees_no_customer_details()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var kitchen = await r.PairAsync(DeviceRole.Kitchen);
        var soup = await r.AddProductAsync("Çorba", 5000);
        var table = (await r.TablesAsync())[0].Id;
        var atTable = await r.OrderAsync(table, (soup, 1));
        var takeaway = await r.Till.PostOk<OrderDto>("/api/takeaway", New(Ayse, (soup, 1)));

        Assert.Null(atTable.Customer);
        await r.Till.Post($"/api/takeaway/{atTable.Id}/items", TestRestaurant.Items((soup, 1))).ShouldFail(HttpStatusCode.NotFound);
        await r.Till.Post($"/api/orders/{takeaway.Id}/move", new MoveRequest(table)).ShouldFail(HttpStatusCode.Conflict, "taşınamaz");
        await kitchen.GetAsync("/api/takeaway").ShouldFail(HttpStatusCode.Forbidden);
        await kitchen.GetAsync($"/api/takeaway/{takeaway.Id}").ShouldFail(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Open_bills_survive_the_upgrade_from_the_first_version()
    {
        var old = await TestRestaurant.OpenAsync();
        var soup = await old.AddProductAsync("Çorba", 5000);
        var order = await old.OrderAsync((await old.TablesAsync())[0].Id, (soup, 3));
        await old.PayAsync(order.Id, 4000);
        await old.StopAsync();

        // Veritabanı ilk sürümdeki tablo yapısına geri alınır; açılışta yeniden güncellenmesi gerekir.
        await using (var db = new AppDb(new DbContextOptionsBuilder<AppDb>()
            .UseSqlite(DataPaths.ConnectionStringFor(old.Paths.Database, pooling: false)).Options))
            await db.Database.MigrateAsync("20261218203319_Baslangic");

        await using var updated = await TestRestaurant.OpenAsync(setup: false, folder: old.Folder);
        var bill = (await updated.TablesAsync())[0].Order!;
        Assert.Equal((15000L, 11000L, 3), (bill.Total, bill.Remaining, bill.ItemCount));
        Assert.Contains(Directory.GetFiles(updated.Paths.Backups), f => Path.GetFileName(f).StartsWith("guncelleme-oncesi-"));
        await updated.Till.PostOk<OrderDto>("/api/takeaway", New(Ayse, (soup, 1)));
        Assert.False((await updated.PayAsync(bill.Id, 11000)).IsOpen);
    }
}
