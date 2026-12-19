using System.Net;
using System.Net.Http.Json;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class PrintTests
{
    private const string Kitchen = "Mutfak yazıcısı", Bill = "Kasa yazıcısı";

    private static async Task<TestRestaurant> OpenAsync(string? kitchen = Kitchen, string? bill = Bill)
    {
        var r = await TestRestaurant.OpenAsync();
        await SelectAsync(r, kitchen, bill);
        return r;
    }

    private static async Task SelectAsync(TestRestaurant r, string? kitchen, string? bill) =>
        (await r.Till.PutAsJsonAsync("/api/admin/printers", new PrintersRequest(kitchen, bill))).EnsureSuccessStatusCode();

    /// <summary>Arka plandaki yazdırmanın bitmesini bekler.</summary>
    private static async Task<List<Receipt>> PrintedAsync(TestRestaurant r)
    {
        await r.UseAsync<KitchenPrintWorker>(w => w.RunAsync());
        return [.. r.Printer.Printed.Select(p => p.Receipt)];
    }

    private static List<string> Texts(Receipt receipt) => [.. receipt.Lines.Select(l => l.Text)];
    private static Task<PrintingDto> StateAsync(HttpClient client) => client.GetOk<PrintingDto>("/api/printing");

    [Fact]
    public async Task Kitchen_ticket_prints_once_with_only_kitchen_items()
    {
        await using var r = await OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter, "Elif");
        var soup = await r.AddProductAsync("Çorba", 100_00);
        var cola = await r.AddProductAsync("Kola", 50_00, kitchen: false);
        var table = (await r.TablesAsync())[0];
        var request = new SubmitItemsRequest(Guid.NewGuid(), [new(soup.Id, 2, "Az tuzlu"), new(cola.Id, 1, null)]);

        await waiter.PostOk($"/api/tables/{table.Id}/items", request);
        await waiter.PostOk($"/api/tables/{table.Id}/items", request); // Yanıtı kaybolan telefon aynısını yeniden gönderir.

        var ticket = Assert.Single(await PrintedAsync(r));
        Assert.Equal(Kitchen, r.Printer.Printed[0].Printer);
        Assert.Equal(table.Name, ticket.Lines[0].Text);
        Assert.Contains("Elif", ticket.Lines[1].Text);
        Assert.Contains("2 x Çorba", Texts(ticket));
        Assert.Contains("NOT: Az tuzlu", Texts(ticket));
        Assert.DoesNotContain(ticket.Lines, l => l.Text.Contains("Kola") || l.Amount != "");
    }

    [Fact]
    public async Task Nothing_prints_for_drinks_or_without_a_kitchen_printer()
    {
        await using var r = await OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 100_00);
        var cola = await r.AddProductAsync("Kola", 50_00, kitchen: false);
        var table = (await r.TablesAsync())[0];

        await r.OrderAsync(table.Id, (cola, 1));
        await SelectAsync(r, null, Bill);
        await r.OrderAsync(table.Id, (soup, 1));
        await SelectAsync(r, Kitchen, Bill);

        Assert.Empty(await PrintedAsync(r));
    }

    [Fact]
    public async Task Cancelling_tells_the_kitchen_only_while_it_still_matters()
    {
        await using var r = await OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 100_00);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (soup, 3));
        var item = order.Items[0].Id;

        await r.Till.PostOk($"/api/items/{item}/cancel", new CancelItemRequest(1, "Vazgeçti"));
        var cancelled = (await PrintedAsync(r))[1];
        Assert.Equal("İPTAL", cancelled.Lines[0].Text);
        Assert.Contains("1 x Çorba", Texts(cancelled));
        Assert.Contains("Vazgeçti", Texts(cancelled));

        await r.Till.PostOk("/api/items/status", new ItemStatusRequest([item], ItemStatus.Ready));
        await r.Till.PostOk($"/api/items/{item}/cancel", new CancelItemRequest(1, null));
        Assert.Equal(2, (await PrintedAsync(r)).Count);
    }

    [Fact]
    public async Task Broken_printer_does_not_stop_orders_and_tickets_print_in_order_later()
    {
        await using var r = await OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var soup = await r.AddProductAsync("Çorba", 100_00);
        var tables = await r.TablesAsync();
        r.Printer.IsBroken = true;

        await r.OrderAsync(tables[0].Id, (soup, 1));
        r.Time.Advance(TimeSpan.FromMinutes(1));
        await r.OrderAsync(tables[1].Id, (soup, 1));
        Assert.Empty(await PrintedAsync(r));
        Assert.NotNull((await StateAsync(waiter)).KitchenProblem);

        r.Printer.IsBroken = false;
        Assert.Equal([tables[0].Name, tables[1].Name], (await PrintedAsync(r)).Select(p => p.Lines[0].Text));
        Assert.Null((await StateAsync(waiter)).KitchenProblem);
    }

    [Fact]
    public async Task Waiting_tickets_survive_a_restart_but_old_ones_are_dropped()
    {
        var r = await OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 100_00);
        var tables = await r.TablesAsync();
        r.Printer.IsBroken = true;
        await r.OrderAsync(tables[0].Id, (soup, 1));
        await PrintedAsync(r);
        await r.StopAsync();

        await using var again = await TestRestaurant.OpenAsync(setup: false, folder: r.Folder);
        Assert.Equal(tables[0].Name, Assert.Single(await PrintedAsync(again)).Lines[0].Text);

        again.Printer.IsBroken = true;
        await again.OrderAsync(tables[1].Id, (soup, 1));
        await PrintedAsync(again);
        again.Time.Advance(KitchenPrintWorker.MaxAge + TimeSpan.FromMinutes(1));
        again.Printer.IsBroken = false;
        Assert.Single(await PrintedAsync(again));
    }

    [Fact]
    public async Task Paper_problem_is_shown_to_waiters_until_fixed()
    {
        await using var r = await OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        r.Printer.Problem = "Kâğıt bitmiş";
        await PrintedAsync(r);
        Assert.Equal("Kâğıt bitmiş", (await StateAsync(waiter)).KitchenProblem);

        await SelectAsync(r, null, Bill);
        await PrintedAsync(r);
        Assert.Null((await StateAsync(waiter)).KitchenProblem);
    }

    [Fact]
    public async Task Bill_groups_items_and_shows_discount_and_payments()
    {
        await using var r = await OpenAsync(kitchen: null);
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var soup = await r.AddProductAsync("Çorba", 1_250_50);
        var table = (await r.TablesAsync())[0];
        await r.OrderAsync(table.Id, (soup, 1));
        var order = await r.OrderAsync(table.Id, (soup, 2));
        await r.Till.PostOk($"/api/items/{order.Items[0].Id}/cancel", new CancelItemRequest(1, null));
        await r.Till.PostOk($"/api/orders/{order.Id}/discount", new DiscountRequest(0, 101_00));
        await r.PayAsync(order.Id, 400_00);

        await waiter.PostOk($"/api/orders/{order.Id}/print");

        var (printer, bill) = Assert.Single(r.Printer.Printed);
        Assert.Equal(Bill, printer);
        Assert.Equal("Deneme Lokantası", bill.Lines[0].Text);
        Assert.Equal("2.501", bill.Lines.Single(l => l.Text == "2 x Çorba").Amount);
        Assert.Equal("-101", bill.Lines.Single(l => l.Text == "İndirim").Amount);
        Assert.Equal("-400", bill.Lines.Single(l => l.Text == "Ödenen").Amount);
        Assert.Equal("₺2.000", bill.Lines.Single(l => l.Text == "KALAN").Amount);
        Assert.Contains(bill.Lines, l => l.Text.Contains("mali değeri yoktur"));
    }

    [Fact]
    public async Task Takeaway_bill_has_the_address()
    {
        await using var r = await OpenAsync(kitchen: null);
        var soup = await r.AddProductAsync("Çorba", 100_00);
        var order = await r.Till.PostOk<OrderDto>("/api/takeaway",
            new NewTakeawayRequest(Guid.NewGuid(), [new(soup.Id, 1, null)], new("Ayşe", "0500 000 00 00", "Çınar Sokak 1")));
        await r.Till.PostOk($"/api/orders/{order.Id}/print");

        var texts = Texts(Assert.Single(r.Printer.Printed).Receipt);
        Assert.Contains("Paket: Ayşe", texts);
        Assert.Contains("0500 000 00 00", texts);
        Assert.Contains("Çınar Sokak 1", texts);
    }

    [Fact]
    public async Task Failed_bill_is_reported_and_not_printed_later()
    {
        await using var r = await OpenAsync();
        var cola = await r.AddProductAsync("Kola", 50_00, kitchen: false);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (cola, 1));
        r.Printer.IsBroken = true;
        await r.Till.Post($"/api/orders/{order.Id}/print").ShouldFail(HttpStatusCode.Conflict, "yazdıramadı");

        r.Printer.IsBroken = false;
        Assert.Empty(await PrintedAsync(r));

        await SelectAsync(r, Kitchen, null);
        Assert.False((await StateAsync(r.Till)).CanPrintBill);
        await r.Till.Post($"/api/orders/{order.Id}/print").ShouldFail(HttpStatusCode.Conflict, "seçilmemiş");
    }

    [Fact]
    public async Task Only_admin_selects_printers_and_kitchen_cannot_print()
    {
        await using var r = await OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var kitchen = await r.PairAsync(DeviceRole.Kitchen);
        await waiter.GetAsync("/api/admin/printers").ShouldFail(HttpStatusCode.Forbidden);
        await kitchen.Post("/api/orders/1/print").ShouldFail(HttpStatusCode.Forbidden);
        await r.Client().GetAsync("/api/printing").ShouldFail(HttpStatusCode.Unauthorized);
        await r.Till.PutAsJsonAsync("/api/admin/printers", new PrintersRequest("Olmayan", null)).ShouldFail(HttpStatusCode.NotFound);

        // Kablosu çıkmış yazıcının seçimi, öteki yazıcı değiştirilirken silinmez.
        r.Printer.Installed.Remove(Kitchen);
        await SelectAsync(r, Kitchen, null);
        var printers = await r.Till.GetOk<PrintersDto>("/api/admin/printers");
        Assert.Equal((Kitchen, null), (printers.Kitchen, printers.Bill));
        await r.Till.PostOk("/api/admin/printers/test", new TestPrintRequest(Bill));
        Assert.Equal("Deneme fişi", Assert.Single(r.Printer.Printed).Receipt.Name);
    }

    [Fact]
    public async Task Restoring_a_backup_keeps_the_printers_and_prints_nothing_old()
    {
        await using var r = await OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 100_00);
        r.Printer.IsBroken = true;
        await r.OrderAsync((await r.TablesAsync())[0].Id, (soup, 1));
        await PrintedAsync(r);
        var backup = await r.Till.PostOk<BackupName>("/api/admin/backups");
        r.Printer.IsBroken = false;
        Assert.Single(await PrintedAsync(r));
        await SelectAsync(r, Kitchen, null);

        await r.Till.PostOk($"/api/admin/restore/{backup.Name}");

        Assert.Single(await PrintedAsync(r));
        var printers = await r.Till.GetOk<PrintersDto>("/api/admin/printers");
        Assert.Equal((Kitchen, null), (printers.Kitchen, printers.Bill));
    }

    private record BackupName(string Name);

    [Fact]
    public async Task Paid_orders_leave_a_kitchen_that_works_with_paper()
    {
        await using var r = await OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 100_00);
        var tables = await r.TablesAsync();
        var paid = await r.OrderAsync(tables[0].Id, (soup, 1));
        await r.OrderAsync(tables[1].Id, (soup, 1));
        await r.PayAsync(paid.Id, 100_00);
        Assert.Equal(2, (await r.KitchenAsync()).Count);

        r.Time.Advance(TimeSpan.FromHours(4));
        Assert.Equal(tables[1].Name, Assert.Single(await r.KitchenAsync()).TableName);
    }
}
