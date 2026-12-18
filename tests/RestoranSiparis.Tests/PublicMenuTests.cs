using System.Net;
using System.Net.Http.Json;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class PublicMenuTests
{
    private static Task SwitchAsync(TestRestaurant r, bool isOn) => r.Till.PutAsJsonAsync("/api/admin/public-menu", new PublicMenuDto(isOn));

    [Fact]
    public async Task Customers_see_the_menu_only_while_it_is_switched_on()
    {
        await using var r = await TestRestaurant.OpenAsync();
        await r.AddProductAsync("Çay", 3000);
        var customer = r.Client();
        await customer.GetAsync("/api/public/menu").ShouldFail(HttpStatusCode.NotFound);

        await SwitchAsync(r, true);
        Assert.Equal("Çay", (await customer.GetOk<List<PublicCategoryDto>>("/api/public/menu")).Single().Products.Single().Name);
        // Menüyü görmek başka hiçbir kapıyı açmaz.
        await customer.GetAsync("/api/menu").ShouldFail(HttpStatusCode.Unauthorized);
        await customer.GetAsync("/api/tables").ShouldFail(HttpStatusCode.Unauthorized);
        await customer.PutAsJsonAsync("/api/admin/public-menu", new PublicMenuDto(false)).ShouldFail(HttpStatusCode.Unauthorized);

        await SwitchAsync(r, false);
        await customer.GetAsync("/api/public/menu").ShouldFail(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Customers_do_not_see_stock_levels_or_products_off_sale()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var soup = await r.AddProductAsync("Çorba", 12000, stock: 7);
        var kebab = await r.AddProductAsync("Kebap", 40000, stock: 1);
        await r.Till.PutAsJsonAsync($"/api/admin/products/{(await r.AddProductAsync("Gizli ürün", 5000)).Id}",
            new ProductRequest(soup.CategoryId, "Gizli ürün", "", 5000, null, false, false, 0, 2));
        await r.AddProductAsync("Boş kategoride tek ürün", 1000, kitchen: false);
        var drink = await r.ProductAsync("Boş kategoride tek ürün");
        await r.Till.DeleteAsync($"/api/admin/products/{drink.Id}");
        await r.OrderAsync((await r.TablesAsync())[0].Id, (kebab, 1));
        await SwitchAsync(r, true);

        var body = await r.Client().GetStringAsync("/api/public/menu");
        Assert.DoesNotContain("stock", body, StringComparison.OrdinalIgnoreCase);
        var category = Assert.Single(await r.Client().GetOk<List<PublicCategoryDto>>("/api/public/menu"));
        Assert.Equal([("Çorba", false), ("Kebap", true)], category.Products.Select(p => (p.Name, p.IsSoldOut)));
    }

    [Fact]
    public async Task Waiter_can_change_the_name_written_on_new_orders()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var table = (await r.TablesAsync())[0].Id;
        var phone = await r.PairAsync(DeviceRole.Waiter, "Ayşe");
        await phone.PostOk($"/api/tables/{table}/items", TestRestaurant.Items((tea, 1)));
        Assert.Equal(HttpStatusCode.OK, (await phone.PutAsJsonAsync("/api/me", new RenameRequest(" Mehmet "))).StatusCode);
        var order = await phone.PostOk<OrderDto>($"/api/tables/{table}/items", TestRestaurant.Items((tea, 2)));
        Assert.Equal(["Ayşe", "Mehmet"], order.Items.Select(i => i.CreatedBy));

        await phone.PutAsJsonAsync("/api/me", new RenameRequest(" ")).ShouldFail(HttpStatusCode.BadRequest);
        var kitchen = await r.PairAsync(DeviceRole.Kitchen);
        await kitchen.PutAsJsonAsync("/api/me", new RenameRequest("Başkası")).ShouldFail(HttpStatusCode.Forbidden);
    }
}
