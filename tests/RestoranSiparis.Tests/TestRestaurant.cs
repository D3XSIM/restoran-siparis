using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RestoranSiparis.Server;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Security;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

/// <summary>Geçici klasörde çalışan gerçek bir sunucu; testler ona telefonlar gibi HTTP ile bağlanır.</summary>
public sealed class TestRestaurant : IAsyncDisposable
{
    public const string Password = "gizli-sifre";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly ServerHost _host;
    private readonly List<HttpClient> _clients = [];

    private TestRestaurant(ServerHost host, string folder, FakeTime time, List<BackupDrive> drives)
    {
        Drives = drives;
        _host = host;
        Folder = folder;
        Time = time;
        Paths = host.Services.GetRequiredService<DataPaths>();
    }

    public string Folder { get; }
    public FakeTime Time { get; }
    public HttpClient Till { get; private set; } = null!;
    public string RecoveryCode { get; private set; } = "";
    public DataPaths Paths { get; }
    /// <summary>Takılı sayılan bellekler. Testler gerçek disklere dokunmaz.</summary>
    public List<BackupDrive> Drives { get; }
    public FakePrinter Printer { get; private init; } = null!;
    /// <summary>GitHub'daki son sürüm yerine geçer. Testler internete çıkmaz.</summary>
    public Func<string?> LatestRelease { get; set; } = () => null;

    /// <param name="folder">Verilirse o klasördeki mevcut işletme yeniden açılır.</param>
    public static async Task<TestRestaurant> OpenAsync(bool setup = true, string? folder = null)
    {
        folder ??= Path.Combine(Path.GetTempPath(), "restoran-test-" + Guid.NewGuid().ToString("N"));
        var time = new FakeTime();
        var drives = new List<BackupDrive>();
        var printer = new FakePrinter();
        TestRestaurant? restaurant = null;
        var host = await ServerHost.StartAsync(new ServerOptions(folder)
        {
            Port = 0, LoopbackOnly = true, Time = time, FindBackupDrives = () => [.. drives],
            Printer = printer, FindLatestRelease = _ => Task.FromResult(restaurant?.LatestRelease())
        });
        restaurant = new TestRestaurant(host, folder, time, drives) { Printer = printer };
        var link = await host.CreateTillLinkAsync();
        restaurant.Till = restaurant.Client(link.Split("#token=")[1]);
        if (setup) await restaurant.SetupAsync();
        return restaurant;
    }

    public async Task SetupAsync()
    {
        var result = await Till.PostOk<SetupResult>("/api/admin/setup", new SetupRequest("Deneme Lokantası", Password, 4, false));
        RecoveryCode = result.RecoveryCode;
        UseAdmin(result.AdminToken);
    }

    public void UseAdmin(string token)
    {
        Till.DefaultRequestHeaders.Remove(Access.AdminHeader);
        Till.DefaultRequestHeaders.Add(Access.AdminHeader, token);
    }

    public async Task LoginAsync() =>
        UseAdmin((await Till.PostOk<TokenDto>("/api/admin/login", new LoginRequest(Password))).Token);

    private record TokenDto(string Token);

    public HttpClient Client(string? token = null)
    {
        var client = new HttpClient { BaseAddress = new Uri(_host.LocalUrl) };
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _clients.Add(client);
        return client;
    }

    public string NewPairingCode(DeviceRole role) => _host.Services.GetRequiredService<PairingService>().Create(role).Code;

    public async Task<HttpClient> PairAsync(DeviceRole role, string name = "Cihaz")
    {
        var result = await Client().PostOk<PairResult>("/api/pair", new PairRequest(NewPairingCode(role), name));
        return Client(result.Token);
    }

    public async Task<ProductDto> AddProductAsync(string name, long price, int? stock = null, bool kitchen = true)
    {
        var category = kitchen ? "Yemek" : "İçecek";
        if ((await MenuAsync()).All(c => c.Name != category))
            await Till.PostOk("/api/admin/categories", new CategoryRequest(category, kitchen));
        var categoryId = (await MenuAsync()).Single(c => c.Name == category).Id;
        await Till.PostOk("/api/admin/products",
            new ProductRequest(categoryId, name, "", price, null, true, stock is not null, stock ?? 0, 2));
        return await ProductAsync(name);
    }

    public Task<List<CategoryDto>> MenuAsync() => Till.GetOk<List<CategoryDto>>("/api/menu");
    public async Task<ProductDto> ProductAsync(string name) => (await MenuAsync()).SelectMany(c => c.Products).Single(p => p.Name == name);
    public async Task<List<TableDto>> TablesAsync() => [.. (await Till.GetOk<List<SectionDto>>("/api/tables")).SelectMany(s => s.Tables)];
    public Task<List<KitchenTicketDto>> KitchenAsync() => Till.GetOk<List<KitchenTicketDto>>("/api/kitchen");

    public static SubmitItemsRequest Items(params (ProductDto Product, int Quantity)[] lines) =>
        new(Guid.NewGuid(), [.. lines.Select(l => new NewItem(l.Product.Id, l.Quantity, null))]);

    public async Task<OrderDto> OrderAsync(int tableId, params (ProductDto Product, int Quantity)[] lines) =>
        await Till.PostOk<OrderDto>($"/api/tables/{tableId}/items", Items(lines));

    public Task<OrderDto> PayAsync(int orderId, long amount, PaymentMethod method = PaymentMethod.Cash) =>
        Till.PostOk<OrderDto>($"/api/orders/{orderId}/payments", new PaymentRequest(Guid.NewGuid(), method, amount));

    /// <summary>Arka planda çalışan bir servisi, zamanını beklemeden çalıştırır.</summary>
    public async Task UseAsync<T>(Func<T, Task> work) where T : notnull
    {
        await using var scope = _host.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<T>());
    }

    /// <summary>Sunucuyu kapatır ama verisini bırakır.</summary>
    public async Task StopAsync()
    {
        _clients.ForEach(c => c.Dispose());
        await _host.DisposeAsync();
        using var connection = new SqliteConnection(Paths.ConnectionString);
        SqliteConnection.ClearPool(connection);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        Directory.Delete(Folder, recursive: true);
    }
}

/// <summary>Kâğıda basmaz, gelen fişleri saklar.</summary>
public class FakePrinter : IReceiptPrinter
{
    private readonly ConcurrentQueue<(string Printer, Receipt Receipt)> _printed = new();

    public List<string> Installed { get; } = ["Mutfak yazıcısı", "Kasa yazıcısı"];
    public bool IsBroken { get; set; }
    public string? Problem { get; set; }
    public List<(string Printer, Receipt Receipt)> Printed => [.. _printed];

    public List<string> FindAll() => [.. Installed];
    public string? FindProblem(string printer) => Problem;

    public void Print(string printer, Receipt receipt)
    {
        if (IsBroken || !Installed.Contains(printer)) throw new InvalidOperationException("Yazıcı yok");
        _printed.Enqueue((printer, receipt));
    }
}

public class FakeTime : TimeProvider
{
    private TimeSpan _offset;
    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _offset;
    public void Advance(TimeSpan by) => _offset += by;
}

public static class HttpTestExtensions
{
    public static async Task<T> GetOk<T>(this HttpClient client, string url) => await Read<T>(await client.GetAsync(url));

    public static async Task<T> PostOk<T>(this HttpClient client, string url, object? body = null) =>
        await Read<T>(await client.Post(url, body));

    public static async Task PostOk(this HttpClient client, string url, object? body = null) =>
        await EnsureOk(await client.Post(url, body));

    public static Task<HttpResponseMessage> Post(this HttpClient client, string url, object? body = null) =>
        client.PostAsJsonAsync(url, body ?? new { }, TestRestaurant.Json);

    public static async Task ShouldFail(this Task<HttpResponseMessage> request, HttpStatusCode status, string? messagePart = null)
    {
        var response = await request;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Beklenen {status}, gelen {response.StatusCode}: {body}");
        if (messagePart is not null)
            Assert.Contains(messagePart, JsonDocument.Parse(body).RootElement.GetProperty("error").GetString());
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        await EnsureOk(response);
        return (await response.Content.ReadFromJsonAsync<T>(TestRestaurant.Json))!;
    }

    private static async Task EnsureOk(HttpResponseMessage response) =>
        Assert.True(response.IsSuccessStatusCode, $"{response.RequestMessage?.RequestUri}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
}
