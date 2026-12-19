using System.Net;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class UpdateTests
{
    private static async Task<string?> LatestAsync(TestRestaurant r, string? tag)
    {
        r.LatestRelease = () => tag;
        await r.UseAsync<UpdateChecker>(u => u.CheckAsync());
        return (await r.Till.GetOk<UpdateDto>("/api/admin/update")).Latest;
    }

    [Fact]
    public async Task Admin_hears_only_about_newer_versions()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var current = Version.Parse((await r.Till.GetOk<UpdateDto>("/api/admin/update")).Current);

        Assert.Equal("99.0.10", await LatestAsync(r, "v99.0.10"));
        Assert.Null(await LatestAsync(r, $"v{current}"));
        Assert.Equal($"{current.Major}.{current.Minor}.{current.Build + 1}", await LatestAsync(r, $"v{current.Major}.{current.Minor}.{current.Build + 1}"));
        Assert.Null(await LatestAsync(r, "v0.9.9"));
        Assert.Null(await LatestAsync(r, "son-surum"));
        Assert.Null(await LatestAsync(r, null));
    }

    [Fact]
    public async Task Missing_internet_is_ignored_and_keeps_the_last_answer()
    {
        await using var r = await TestRestaurant.OpenAsync();
        await LatestAsync(r, "v99.0.0");

        r.LatestRelease = () => throw new HttpRequestException("internet yok");
        await r.UseAsync<UpdateChecker>(async u => Assert.False(await u.CheckAsync()));

        Assert.Equal("99.0.0", (await r.Till.GetOk<UpdateDto>("/api/admin/update")).Latest);
    }

    [Fact]
    public async Task Waiters_do_not_see_updates()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        await waiter.GetAsync("/api/admin/update").ShouldFail(HttpStatusCode.Forbidden);
    }
}
