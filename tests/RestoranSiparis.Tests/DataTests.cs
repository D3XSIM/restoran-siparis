using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class DataTests
{
    [Fact]
    public async Task Data_survives_a_restart()
    {
        var first = await TestRestaurant.OpenAsync();
        var tea = await first.AddProductAsync("Çay", 3000);
        await first.OrderAsync((await first.TablesAsync())[0].Id, (tea, 2));
        await first.StopAsync();

        await using var second = await TestRestaurant.OpenAsync(setup: false, folder: first.Folder);
        Assert.Equal("Deneme Lokantası", (await second.Till.GetOk<AppearanceDto>("/api/public")).Name);
        Assert.Equal(6000, (await second.TablesAsync())[0].Order!.Total);
    }

    [Fact]
    public async Task Restore_brings_back_data_but_keeps_password_and_devices()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var removed = await r.PairAsync(DeviceRole.Waiter, "Kaybolan telefon");
        await r.AddProductAsync("Çay", 3000);
        var backup = (await r.Till.PostOk<NameDto>("/api/admin/backups")).Name;

        await r.AddProductAsync("Sonradan eklenen", 100);
        var kept = await r.PairAsync(DeviceRole.Waiter, "Yeni telefon");
        var lost = (await r.Till.GetOk<List<DeviceDto>>("/api/admin/devices")).Single(d => d.Name == "Kaybolan telefon");
        await r.Till.DeleteAsync($"/api/admin/devices/{lost.Id}");

        await r.Till.PostOk($"/api/admin/restore/{backup}");

        Assert.Equal("Çay", Assert.Single((await r.MenuAsync()).SelectMany(c => c.Products)).Name);
        await removed.GetAsync("/api/tables").ShouldFail(HttpStatusCode.Unauthorized);
        await kept.GetOk<List<SectionDto>>("/api/tables");
        await r.Till.PostOk("/api/admin/login", new LoginRequest(TestRestaurant.Password));
        Assert.Contains(await r.Till.GetOk<List<BackupDto>>("/api/admin/backups"), b => b.Name.StartsWith("geri-yukleme-oncesi-"));
        // Geri yüklenen veritabanı yazılabilir durumda olmalı.
        await r.AddProductAsync("Ayran", 5000);
    }

    [Fact]
    public async Task Backup_can_be_moved_to_another_computer()
    {
        await using var old = await TestRestaurant.OpenAsync();
        await old.AddProductAsync("Çay", 3000);
        var name = (await old.Till.PostOk<NameDto>("/api/admin/backups")).Name;
        var file = await old.Till.GetByteArrayAsync($"/api/admin/backups/{name}");

        await using var fresh = await TestRestaurant.OpenAsync();
        var response = await fresh.Till.PostAsync("/api/admin/restore",
            new MultipartFormDataContent { { new ByteArrayContent(file), "file", "yedek.zip" } });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(3000, (await fresh.ProductAsync("Çay")).Price);
    }

    [Fact]
    public async Task Broken_or_foreign_backups_do_not_touch_live_data()
    {
        await using var r = await TestRestaurant.OpenAsync();
        await r.AddProductAsync("Çay", 3000);

        await Restore("zip değil"u8.ToArray()).ShouldFail(HttpStatusCode.BadRequest);
        await Restore(Zip(("baska.txt", "x"u8.ToArray()))).ShouldFail(HttpStatusCode.BadRequest, "yedeği değil");
        await Restore(Zip(("restoran.db", "bozuk veritabanı içeriği"u8.ToArray()))).ShouldFail(HttpStatusCode.BadRequest);
        Assert.Equal(3000, (await r.ProductAsync("Çay")).Price);
        Assert.Empty(Directory.EnumerateDirectories(r.Folder, "gecici-*"));

        Task<HttpResponseMessage> Restore(byte[] file) =>
            r.Till.PostAsync("/api/admin/restore", new MultipartFormDataContent { { new ByteArrayContent(file), "file", "a.zip" } });
    }

    [Theory]
    [InlineData("..%2Frestoran.db")]
    [InlineData("yok.zip")]
    public async Task Backup_download_stays_inside_the_backup_folder(string name)
    {
        await using var r = await TestRestaurant.OpenAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await r.Till.GetAsync($"/api/admin/backups/{name}")).StatusCode);
    }

    [Fact]
    public async Task Daily_backups_are_created_once_a_day_and_pruned()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var backups = new BackupService(r.Paths, new RequestGate(), null!, r.Time);
        for (var day = 0; day < BackupService.DailyBackupsToKeep + 3; day++)
        {
            await backups.EnsureDailyAsync();
            await backups.EnsureDailyAsync();
            r.Time.Advance(TimeSpan.FromDays(1));
        }
        Assert.Equal(BackupService.DailyBackupsToKeep, Directory.GetFiles(r.Paths.Backups, "gunluk-*.zip").Length);
    }

    [Fact]
    public async Task Editing_a_product_does_not_overwrite_stock_sold_meanwhile()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var cola = await r.AddProductAsync("Kola", 8000, stock: 10);
        await r.OrderAsync((await r.TablesAsync())[0].Id, (cola, 4));
        await r.Till.PutAsync($"/api/admin/products/{cola.Id}", JsonContent.Create(
            new ProductRequest(cola.CategoryId, "Kola 330 ml", "", 8500, null, true, true, 10, 2)));
        Assert.Equal(6, (await r.ProductAsync("Kola 330 ml")).Stock);

        await r.Till.PostOk($"/api/admin/products/{cola.Id}/stock", new StockRequest(24, null));
        Assert.Equal(30, (await r.ProductAsync("Kola 330 ml")).Stock);
        await r.Till.Post($"/api/admin/products/{cola.Id}/stock", new StockRequest(-31, null)).ShouldFail(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Tables_and_categories_in_use_are_protected()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var table = (await r.TablesAsync())[0].Id;
        var order = await r.OrderAsync(table, (tea, 1));

        await r.Till.DeleteAsync($"/api/admin/tables/{table}").ShouldFail(HttpStatusCode.Conflict, "Açık hesabı");
        await r.Till.DeleteAsync($"/api/admin/categories/{tea.CategoryId}").ShouldFail(HttpStatusCode.Conflict);
        await r.PayAsync(order.Id, 3000);
        Assert.True((await r.Till.DeleteAsync($"/api/admin/tables/{table}")).IsSuccessStatusCode);
        Assert.True((await r.Till.DeleteAsync($"/api/admin/products/{tea.Id}")).IsSuccessStatusCode);
        Assert.Equal(3, (await r.TablesAsync()).Count);
    }

    [Fact]
    public async Task Sample_menu_is_added_on_request()
    {
        await using var r = await TestRestaurant.OpenAsync(setup: false);
        await r.Till.PostOk("/api/admin/setup", new SetupRequest("Örnek", TestRestaurant.Password, 12, true));
        Assert.Equal(12, (await r.TablesAsync()).Count);
        Assert.True((await r.MenuAsync()).Count >= 5);
    }

    private static byte[] Zip(params (string Name, byte[] Content)[] files)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, content) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(content);
            }
        return buffer.ToArray();
    }

    private record NameDto(string Name);
}
