using System.Net;
using System.Net.Http.Json;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class OptionTests
{
    private static readonly OptionGroup Portion = new("Porsiyon", false, [new("Tek", 0), new("Bir buçuk", 20000), new("Yarım", -15000)]);
    private static readonly OptionGroup Extra = new("Ekstra", true, [new("Lavaş", 2000), new("Peynir", 3000)]);

    private static Task<HttpResponseMessage> SetOptions(TestRestaurant r, ProductDto product, params OptionGroup[] groups) =>
        r.Till.PutAsJsonAsync($"/api/admin/products/{product.Id}", new ProductRequest(product.CategoryId, product.Name, "",
            product.Price, null, true, product.TrackStock, 0, 2, [.. groups]), TestRestaurant.Json);

    private static async Task<ProductDto> AddKebabAsync(TestRestaurant r, int? stock = null)
    {
        var product = await r.AddProductAsync("Kebap", 40000, stock);
        (await SetOptions(r, product, Portion, Extra)).EnsureSuccessStatusCode();
        return await r.ProductAsync("Kebap");
    }

    private static SubmitItemsRequest Submit(ProductDto product, int quantity, params (string Group, string Name)[] options) =>
        new(Guid.NewGuid(), [new(product.Id, quantity, null, [.. options.Select(o => new ChosenOption(o.Group, o.Name))])]);

    [Fact]
    public async Task Chosen_options_change_the_price_and_reach_the_kitchen()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var kebab = await AddKebabAsync(r);
        Assert.Equal(["Porsiyon", "Ekstra"], kebab.OptionGroups.Select(g => g.Name));
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var url = $"/api/tables/{(await r.TablesAsync())[0].Id}/items";

        await waiter.PostOk(url, Submit(kebab, 2, ("Ekstra", "Peynir"), ("Porsiyon", "Bir buçuk"), ("Ekstra", "Lavaş")));
        var order = await waiter.PostOk<OrderDto>(url, Submit(kebab, 1, ("Porsiyon", "Yarım")));

        Assert.Equal([("Bir buçuk, Lavaş, Peynir", 65000L), ("Yarım", 25000L)], order.Items.Select(i => (i.Options, i.UnitPrice)));
        Assert.Equal(155000, order.Total);
        Assert.Equal(["Bir buçuk, Lavaş, Peynir", "Yarım"], (await r.KitchenAsync()).SelectMany(t => t.Items).Select(i => i.Options));

        // Seçenek sonradan değişse de açık hesaptaki satır aynı kalır, kısmi iptalde de korunur.
        (await SetOptions(r, kebab)).EnsureSuccessStatusCode();
        order = await r.Till.PostOk<OrderDto>($"/api/items/{order.Items[0].Id}/cancel", new CancelItemRequest(1, null));
        Assert.Equal(("Bir buçuk, Lavaş, Peynir", 65000L, ItemStatus.Cancelled),
            (order.Items[^1].Options, order.Items[^1].UnitPrice, order.Items[^1].Status));
        Assert.Equal(90000, order.Total);
    }

    [Fact]
    public async Task Missing_unknown_or_extra_choices_are_rejected_without_touching_stock()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var kebab = await AddKebabAsync(r, stock: 5);
        var table = (await r.TablesAsync())[0];
        SubmitItemsRequest[] wrong =
        [
            Submit(kebab, 1),
            Submit(kebab, 1, ("Ekstra", "Lavaş")),
            Submit(kebab, 1, ("Porsiyon", "Tek"), ("Porsiyon", "Yarım")),
            Submit(kebab, 1, ("Porsiyon", "Duble")),
            Submit(kebab, 1, ("Porsiyon", "Tek"), ("Sos", "Acı")),
            Submit(kebab, 1, ("Porsiyon", "Tek"), ("Ekstra", "Lavaş"), ("Ekstra", "Lavaş"))
        ];
        foreach (var request in wrong)
            await r.Till.Post($"/api/tables/{table.Id}/items", request).ShouldFail(HttpStatusCode.Conflict, "seçenekler değişmiş");

        Assert.Null((await r.TablesAsync())[0].Order);
        Assert.Equal(5, (await r.ProductAsync("Kebap")).Stock);
    }

    [Fact]
    public async Task Admin_cannot_save_broken_options()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var kebab = await AddKebabAsync(r);
        await SetOptions(r, kebab, Portion, Portion).ShouldFail(HttpStatusCode.BadRequest, "iki kez");
        await SetOptions(r, kebab, new OptionGroup("Boy", false, [new("Az", 0), new(" Az ", 100)])).ShouldFail(HttpStatusCode.BadRequest, "iki kez");
        await SetOptions(r, kebab, new OptionGroup("Boy", false, [])).ShouldFail(HttpStatusCode.BadRequest, "1 ile 20");
        await SetOptions(r, kebab, new OptionGroup(" ", false, [new("Az", 0)])).ShouldFail(HttpStatusCode.BadRequest, "boş olamaz");
        await SetOptions(r, kebab, Portion, new OptionGroup("Eksik", true, [new("Etsiz", -30000)])).ShouldFail(HttpStatusCode.BadRequest, "sıfırın altına");
        Assert.Equal(2, (await r.ProductAsync("Kebap")).OptionGroups.Count);
    }
}
