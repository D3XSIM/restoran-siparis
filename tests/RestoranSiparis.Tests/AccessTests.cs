using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Security;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class AccessTests
{
    [Theory]
    [InlineData("/api/me")]
    [InlineData("/api/menu")]
    [InlineData("/api/tables")]
    [InlineData("/api/kitchen")]
    [InlineData("/api/admin/devices")]
    [InlineData("/hub")]
    public async Task Unpaired_device_sees_nothing(string url)
    {
        await using var r = await TestRestaurant.OpenAsync();
        await r.Client().GetAsync(url).ShouldFail(HttpStatusCode.Unauthorized);
        await r.Client("uydurma-jeton").GetAsync(url).ShouldFail(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Roles_are_enforced_by_the_server()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var kitchen = await r.PairAsync(DeviceRole.Kitchen);
        var tea = await r.AddProductAsync("Çay", 3000);
        var table = (await r.TablesAsync())[0].Id;
        var order = await r.OrderAsync(table, (tea, 1));
        var payment = new PaymentRequest(Guid.NewGuid(), PaymentMethod.Cash, 3000);

        await waiter.Post($"/api/orders/{order.Id}/payments", payment).ShouldFail(HttpStatusCode.Forbidden);
        await waiter.Post($"/api/orders/{order.Id}/discount", new DiscountRequest(100, 0)).ShouldFail(HttpStatusCode.Forbidden);
        await waiter.GetAsync("/api/kitchen").ShouldFail(HttpStatusCode.Forbidden);
        await waiter.Post("/api/items/status", new ItemStatusRequest([order.Items[0].Id], ItemStatus.Ready)).ShouldFail(HttpStatusCode.Conflict);
        await waiter.Post("/api/admin/login", new LoginRequest(TestRestaurant.Password)).ShouldFail(HttpStatusCode.Forbidden);
        await kitchen.GetAsync("/api/tables").ShouldFail(HttpStatusCode.Forbidden);
        await kitchen.Post($"/api/tables/{table}/items", TestRestaurant.Items((tea, 1))).ShouldFail(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Pairing_code_works_once_and_expires()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var code = r.NewPairingCode(DeviceRole.Waiter);
        await r.Client().PostOk<PairResult>("/api/pair", new PairRequest(code, "Telefon"));
        await r.Client().Post("/api/pair", new PairRequest(code, "Başkası")).ShouldFail(HttpStatusCode.BadRequest, "daha önce kullanılmış");

        var late = r.NewPairingCode(DeviceRole.Waiter);
        r.Time.Advance(PairingService.Lifetime);
        await r.Client().Post("/api/pair", new PairRequest(late, "Geç kalan")).ShouldFail(HttpStatusCode.BadRequest, "süresi dolmuş");
    }

    [Fact]
    public async Task Removed_device_loses_access_immediately()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter, "Eski telefon");
        var devices = await r.Till.GetOk<List<DeviceDto>>("/api/admin/devices");

        Assert.True((await r.Till.DeleteAsync($"/api/admin/devices/{devices.Single(d => d.Name == "Eski telefon").Id}")).IsSuccessStatusCode);
        await waiter.GetAsync("/api/tables").ShouldFail(HttpStatusCode.Unauthorized);
        await r.Till.DeleteAsync($"/api/admin/devices/{devices.Single(d => d.IsLocal).Id}").ShouldFail(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Admin_needs_password_and_session_expires()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var expired = (HttpStatusCode)Access.AdminRequiredStatus;
        r.Time.Advance(AdminSessions.IdleTimeout + TimeSpan.FromMinutes(1));
        await r.Till.GetAsync("/api/admin/devices").ShouldFail(expired);

        await r.Till.Post("/api/admin/login", new LoginRequest("yanlış")).ShouldFail(HttpStatusCode.BadRequest, "Şifre yanlış");
        r.UseAdmin((await r.Till.PostOk<TokenDto>("/api/admin/login", new LoginRequest(TestRestaurant.Password))).Token);
        await r.Till.GetOk<List<DeviceDto>>("/api/admin/devices");
        await r.Till.PostOk("/api/admin/logout");
        await r.Till.GetAsync("/api/admin/devices").ShouldFail(expired);
    }

    [Fact]
    public async Task Admin_session_cannot_be_used_from_another_device()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var otherTill = await r.PairAsync(DeviceRole.Till);
        var stolen = r.Till.DefaultRequestHeaders.GetValues(Access.AdminHeader).Single();
        otherTill.DefaultRequestHeaders.Add(Access.AdminHeader, stolen);
        await otherTill.GetAsync("/api/admin/devices").ShouldFail((HttpStatusCode)Access.AdminRequiredStatus);
    }

    [Fact]
    public async Task Repeated_wrong_passwords_are_locked_out_even_with_the_right_one()
    {
        await using var r = await TestRestaurant.OpenAsync();
        for (var i = 0; i < 5; i++) await r.Till.Post("/api/admin/login", new LoginRequest("yanlış")).ShouldFail(HttpStatusCode.BadRequest);
        await r.Till.Post("/api/admin/login", new LoginRequest(TestRestaurant.Password)).ShouldFail(HttpStatusCode.TooManyRequests);
        r.Time.Advance(TimeSpan.FromSeconds(31));
        await r.Till.PostOk<TokenDto>("/api/admin/login", new LoginRequest(TestRestaurant.Password));
    }

    [Fact]
    public async Task Recovery_code_resets_password_once()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var typed = r.RecoveryCode.ToLowerInvariant().Replace("-", " ");
        var result = await r.Till.PostOk<SetupResult>("/api/admin/recover", new RecoverRequest(typed, "yeni-sifre"));
        Assert.NotEqual(r.RecoveryCode, result.RecoveryCode);

        await r.Till.Post("/api/admin/login", new LoginRequest(TestRestaurant.Password)).ShouldFail(HttpStatusCode.BadRequest);
        await r.Till.PostOk<TokenDto>("/api/admin/login", new LoginRequest("yeni-sifre"));
        await r.Till.Post("/api/admin/recover", new RecoverRequest(typed, "baska-sifre")).ShouldFail(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Setup_runs_only_once()
    {
        await using var r = await TestRestaurant.OpenAsync();
        await r.Till.Post("/api/admin/setup", new SetupRequest("Başka", "baska-sifre", 1, false)).ShouldFail(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Uploads_are_checked_by_content()
    {
        await using var r = await TestRestaurant.OpenAsync();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        var saved = await Upload(r.Till, png, "logo.png");
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var name = (await saved.Content.ReadFromJsonAsync<NameDto>())!.Name;
        Assert.Equal("image/png", (await r.Client().GetAsync($"/media/{name}")).Content.Headers.ContentType!.MediaType);

        await Upload(r.Till, "<svg onload=alert(1)>"u8.ToArray(), "logo.png").ShouldFail(HttpStatusCode.BadRequest, "PNG");
        await r.Till.PutAsync("/api/admin/appearance", JsonContent.Create(new AppearanceRequest("Ad", ThemeMode.Dark, "#112233", null, null,
            "../restoran.db", 100, "₺"), options: TestRestaurant.Json)).ShouldFail(HttpStatusCode.BadRequest);
    }

    private static Task<HttpResponseMessage> Upload(HttpClient client, byte[] bytes, string fileName)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return client.PostAsync("/api/admin/media", new MultipartFormDataContent { { content, "file", fileName } });
    }

    private record TokenDto(string Token);
    private record NameDto(string Name);
}
