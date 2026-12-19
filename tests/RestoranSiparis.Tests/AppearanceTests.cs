using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class AppearanceTests
{
    private const string Printer = "Kasa yazıcısı";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static AppearanceRequest Look(string? logo = null, string? tableColor = null, CornerStyle corners = CornerStyle.Normal) =>
        new("Deneme Lokantası", ThemeMode.Dark, "#112233", null, null, logo, 100, "₺", tableColor, corners);

    private static Task<HttpResponseMessage> Put(HttpClient client, string url, object body) =>
        client.PutAsJsonAsync(url, body, TestRestaurant.Json);

    private static async Task<string> UploadLogoAsync(TestRestaurant r)
    {
        var content = new ByteArrayContent(Png);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var response = await r.Till.PostAsync("/api/admin/media", new MultipartFormDataContent { { content, "file", "logo.png" } });
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<NameDto>())!.Name;
    }

    /// <summary>Bir hesap açar, yazdırır ve çıkan fişi döner.</summary>
    private static async Task<Receipt> PrintBillAsync(TestRestaurant r)
    {
        (await Put(r.Till, "/api/admin/printers", new PrintersRequest(null, Printer))).EnsureSuccessStatusCode();
        var tea = await r.AddProductAsync("Çay", 25_00);
        var order = await r.OrderAsync((await r.TablesAsync())[0].Id, (tea, 2));
        await r.Till.PostOk($"/api/orders/{order.Id}/print");
        return r.Printer.Printed[^1].Receipt;
    }

    [Fact]
    public async Task Table_color_and_corners_reach_every_device()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var before = await r.Client().GetOk<AppearanceDto>("/api/public");
        Assert.Null(before.TableColor);
        Assert.Equal(CornerStyle.Normal, before.Corners);

        (await Put(r.Till, "/api/admin/appearance", Look(tableColor: "#b3261e", corners: CornerStyle.Round))).EnsureSuccessStatusCode();

        var after = await r.Client().GetOk<AppearanceDto>("/api/public");
        Assert.Equal("#B3261E", after.TableColor, ignoreCase: true);
        Assert.Equal(CornerStyle.Round, after.Corners);
        await Put(r.Till, "/api/admin/appearance", Look(tableColor: "red")).ShouldFail(HttpStatusCode.BadRequest, "Dolu masa rengi");
        await Put(r.Till, "/api/admin/appearance", Look(corners: (CornerStyle)9)).ShouldFail(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Bill_carries_the_logo_and_own_texts()
    {
        await using var r = await TestRestaurant.OpenAsync();
        (await Put(r.Till, "/api/admin/appearance", Look(await UploadLogoAsync(r)))).EnsureSuccessStatusCode();
        (await Put(r.Till, "/api/admin/receipt", new ReceiptTextDto(" Örnek Sokak 5 \r\n\r\n0500 000 00 00\n", "Teşekkürler", true))).EnsureSuccessStatusCode();

        var receipt = await PrintBillAsync(r);

        Assert.Equal(Png, receipt.Logo);
        var lines = receipt.Lines.Select(l => l.Text).ToList();
        Assert.Equal(["Deneme Lokantası", "Örnek Sokak 5", "0500 000 00 00"], lines[..3]);
        Assert.Equal("Teşekkürler", lines[^2]);
        Assert.Contains("mali değeri yoktur", lines[^1]);
        Assert.All(receipt.Lines.Take(3), l => Assert.True(l.IsCentered));
    }

    [Fact]
    public async Task Bill_prints_without_a_logo_when_it_is_off_or_its_file_is_lost()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var logo = await UploadLogoAsync(r);
        (await Put(r.Till, "/api/admin/appearance", Look(logo))).EnsureSuccessStatusCode();
        (await Put(r.Till, "/api/admin/receipt", new ReceiptTextDto(null, null, false))).EnsureSuccessStatusCode();
        Assert.Null((await PrintBillAsync(r)).Logo);

        (await Put(r.Till, "/api/admin/receipt", new ReceiptTextDto(null, null, true))).EnsureSuccessStatusCode();
        File.Delete(Path.Combine(r.Paths.Uploads, logo));
        await r.Till.PostOk("/api/admin/printers/test", new TestPrintRequest(Printer));
        Assert.Null(r.Printer.Printed[^1].Receipt.Logo);
    }

    [Fact]
    public async Task Receipt_texts_are_limited_and_only_for_the_admin()
    {
        await using var r = await TestRestaurant.OpenAsync();
        await Put(r.Till, "/api/admin/receipt", new ReceiptTextDto(new string('a', 201), "", true)).ShouldFail(HttpStatusCode.BadRequest, "Üst yazı");
        await Put(r.Till, "/api/admin/receipt", new ReceiptTextDto("", "1\n2\n3\n4\n5\n6", true)).ShouldFail(HttpStatusCode.BadRequest, "Alt yazı");

        var waiter = await r.PairAsync(DeviceRole.Waiter);
        Assert.False((await waiter.GetAsync("/api/admin/receipt")).IsSuccessStatusCode);
        Assert.False((await r.Client().GetAsync("/api/admin/receipt")).IsSuccessStatusCode);
    }

    private record NameDto(string Name);
}
