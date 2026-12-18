using System.Net;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class OrderTests
{
    [Fact]
    public async Task Order_goes_from_waiter_to_kitchen_to_payment_and_frees_the_table()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter, "Garson telefonu");
        var kitchen = await r.PairAsync(DeviceRole.Kitchen);
        var kebab = await r.AddProductAsync("Kebap", 42050);
        var table = (await r.TablesAsync())[0];

        var request = new SubmitItemsRequest(Guid.NewGuid(), [new(kebab.Id, 2, "soğansız")]);
        var order = await waiter.PostOk<OrderDto>($"/api/tables/{table.Id}/items", request);
        Assert.Equal(84100, order.Total);

        var ticket = Assert.Single(await kitchen.GetOk<List<KitchenTicketDto>>("/api/kitchen"));
        Assert.Equal((table.Name, "Garson telefonu", "soğansız"), (ticket.TableName, ticket.CreatedBy, ticket.Items[0].Note));
        await kitchen.PostOk("/api/items/status", new ItemStatusRequest([ticket.Items[0].Id], ItemStatus.Ready));
        Assert.Equal(2, (await r.TablesAsync())[0].Order!.ReadyCount);

        await waiter.PostOk("/api/items/status", new ItemStatusRequest([ticket.Items[0].Id], ItemStatus.Served));
        Assert.Empty(await r.KitchenAsync());

        order = await r.PayAsync(order.Id, 84100, PaymentMethod.Card);
        Assert.False(order.IsOpen);
        Assert.Null((await r.TablesAsync())[0].Order);
    }

    [Fact]
    public async Task Split_payment_and_percent_discount_add_up()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 12345);
        var table = (await r.TablesAsync())[0].Id;
        var order = await r.OrderAsync(table, (soup, 1));

        order = await r.Till.PostOk<OrderDto>($"/api/orders/{order.Id}/discount", new DiscountRequest(10, 0));
        Assert.Equal((1235, 11110), (order.Discount, order.Total)); // 1234,5 yukarı yuvarlanır

        order = await r.PayAsync(order.Id, 5000);
        Assert.Equal((true, 6110), (order.IsOpen, order.Remaining));
        await r.Till.Post($"/api/orders/{order.Id}/payments", new PaymentRequest(Guid.NewGuid(), PaymentMethod.Cash, 6111))
            .ShouldFail(HttpStatusCode.Conflict, "fazla");
        Assert.False((await r.PayAsync(order.Id, 6110, PaymentMethod.Card)).IsOpen);
    }

    [Fact]
    public async Task Fixed_discount_never_makes_total_negative_and_free_order_can_be_closed()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (tea, 1));
        await r.Till.Post($"/api/orders/{order.Id}/close").ShouldFail(HttpStatusCode.Conflict);

        order = await r.Till.PostOk<OrderDto>($"/api/orders/{order.Id}/discount", new DiscountRequest(0, 999999));
        Assert.Equal(0, order.Total);
        Assert.False((await r.Till.PostOk<OrderDto>($"/api/orders/{order.Id}/close")).IsOpen);
    }

    [Fact]
    public async Task Later_price_change_does_not_affect_open_order()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var table = (await r.TablesAsync())[0].Id;
        await r.OrderAsync(table, (tea, 1));

        var put = await r.Till.PutAsync($"/api/admin/products/{tea.Id}", System.Net.Http.Json.JsonContent.Create(
            new ProductRequest(tea.CategoryId, "Çay", "", 5000, null, true, false, 0, 2)));
        Assert.True(put.IsSuccessStatusCode);

        Assert.Equal(3000, (await r.Till.GetOk<OrderDto>($"/api/tables/{table}/order")).Total);
        Assert.Equal(8000, (await r.OrderAsync(table, (tea, 1))).Total);
    }

    [Fact]
    public async Task Retrying_the_same_submission_does_not_duplicate_items_or_stock()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var cola = await r.AddProductAsync("Kola", 8000, stock: 10);
        var table = (await r.TablesAsync())[0].Id;
        var request = TestRestaurant.Items((cola, 3));

        var results = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => r.Till.PostOk<OrderDto>($"/api/tables/{table}/items", request)));

        Assert.All(results, o => Assert.Equal(24000, o.Total));
        Assert.Equal(7, (await r.ProductAsync("Kola")).Stock);
    }

    [Fact]
    public async Task Retrying_the_same_payment_does_not_charge_twice()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (tea, 2));
        var payment = new PaymentRequest(Guid.NewGuid(), PaymentMethod.Cash, 3000);

        await r.Till.PostOk<OrderDto>($"/api/orders/{order.Id}/payments", payment);
        order = await r.Till.PostOk<OrderDto>($"/api/orders/{order.Id}/payments", payment);
        Assert.Equal((3000, 1), (order.Paid, order.Payments.Count));
    }

    [Fact]
    public async Task Only_one_device_can_buy_the_last_item()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var dessert = await r.AddProductAsync("Künefe", 22000, stock: 1);
        var tables = await r.TablesAsync();

        var responses = await Task.WhenAll(tables.Select(t =>
            r.Till.Post($"/api/tables/{t.Id}/items", TestRestaurant.Items((dessert, 1)))));

        Assert.Equal(1, responses.Count(x => x.StatusCode == HttpStatusCode.OK));
        Assert.Equal(tables.Count - 1, responses.Count(x => x.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(0, (await r.ProductAsync("Künefe")).Stock);
        // Reddedilen masalarda boş hesap kalmamalı.
        Assert.Single(await r.TablesAsync(), t => t.Order is not null);
    }

    [Fact]
    public async Task Two_devices_opening_the_same_table_share_one_order()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var table = (await r.TablesAsync())[0].Id;

        var orders = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => r.OrderAsync(table, (tea, 1))));

        Assert.Single(orders.Select(o => o.Id).Distinct());
        Assert.Equal(24000, (await r.Till.GetOk<OrderDto>($"/api/tables/{table}/order")).Total);
    }

    [Fact]
    public async Task Partial_cancel_keeps_a_record_and_returns_stock()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var cola = await r.AddProductAsync("Kola", 8000, stock: 10);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (cola, 3));

        order = await r.Till.PostOk<OrderDto>($"/api/items/{order.Items[0].Id}/cancel", new CancelItemRequest(2, "yanlış girildi"));

        Assert.Equal(8000, order.Total);
        var cancelled = Assert.Single(order.Items, i => i.Status == ItemStatus.Cancelled);
        Assert.Equal((2, "yanlış girildi", "Kasa"), (cancelled.Quantity, cancelled.CancelReason, cancelled.CancelledBy));
        Assert.Equal(9, (await r.ProductAsync("Kola")).Stock);
    }

    [Fact]
    public async Task Cancelling_everything_frees_the_table()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (tea, 1));
        order = await r.Till.PostOk<OrderDto>($"/api/items/{order.Items[0].Id}/cancel", new CancelItemRequest(1, null));
        Assert.False(order.IsOpen);
        Assert.Null((await r.TablesAsync())[0].Order);
    }

    [Fact]
    public async Task Paid_amount_protects_against_cancel_until_payment_is_voided()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (tea, 2));
        order = await r.PayAsync(order.Id, 4000);
        var cancel = new CancelItemRequest(1, null);

        await r.Till.Post($"/api/items/{order.Items[0].Id}/cancel", cancel).ShouldFail(HttpStatusCode.Conflict, "ödemeyi geri alın");
        await r.Till.PostOk<OrderDto>($"/api/payments/{order.Payments[0].Id}/void");
        order = await r.Till.PostOk<OrderDto>($"/api/items/{order.Items[0].Id}/cancel", cancel);
        Assert.Equal((3000, 0), (order.Total, order.Paid));
    }

    [Fact]
    public async Task Waiter_cannot_cancel_after_kitchen_started()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var kebab = await r.AddProductAsync("Kebap", 42000);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (kebab, 2));
        var url = $"/api/items/{order.Items[0].Id}/cancel";

        await waiter.PostOk<OrderDto>(url, new CancelItemRequest(1, null));
        await r.Till.PostOk("/api/items/status", new ItemStatusRequest([order.Items[0].Id], ItemStatus.Preparing));
        await waiter.Post(url, new CancelItemRequest(1, null)).ShouldFail(HttpStatusCode.Forbidden);
        await r.Till.PostOk<OrderDto>(url, new CancelItemRequest(1, null));
    }

    [Fact]
    public async Task Order_moves_only_to_an_empty_table()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var tables = await r.TablesAsync();
        var order = await r.OrderAsync(tables[0].Id, (tea, 1));
        await r.OrderAsync(tables[1].Id, (tea, 1));

        await r.Till.Post($"/api/orders/{order.Id}/move", new MoveRequest(tables[1].Id)).ShouldFail(HttpStatusCode.Conflict, "dolu");
        order = await r.Till.PostOk<OrderDto>($"/api/orders/{order.Id}/move", new MoveRequest(tables[2].Id));
        Assert.Equal(tables[2].Name, order.TableName);
        Assert.Contains(await r.KitchenAsync(), t => t.TableName == tables[2].Name);
    }

    [Fact]
    public async Task Drinks_skip_the_kitchen()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var water = await r.AddProductAsync("Su", 2000, kitchen: false);
        await r.OrderAsync((await r.TablesAsync())[0].Id, (water, 1));
        Assert.Empty(await r.KitchenAsync());
    }

    [Fact]
    public async Task Prepaid_items_stay_in_the_kitchen_until_ready()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var kebab = await r.AddProductAsync("Kebap", 42000);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (kebab, 1));
        await r.PayAsync(order.Id, 42000);

        Assert.Single(await r.KitchenAsync());
        await r.Till.PostOk("/api/items/status", new ItemStatusRequest([order.Items[0].Id], ItemStatus.Ready));
        Assert.Empty(await r.KitchenAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100)]
    public async Task Invalid_quantity_is_rejected(int quantity)
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        await r.Till.Post($"/api/tables/{(await r.TablesAsync())[0].Id}/items", TestRestaurant.Items((tea, quantity)))
            .ShouldFail(HttpStatusCode.BadRequest, "Adet");
    }
}
