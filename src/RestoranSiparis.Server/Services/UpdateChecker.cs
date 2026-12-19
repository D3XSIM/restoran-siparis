using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Hosting;

namespace RestoranSiparis.Server.Services;

/// <summary>Yayınlanmış son sürümün etiketini ("v1.2.0") verir; henüz yayın yoksa null.</summary>
public delegate Task<string?> FindLatestRelease(CancellationToken cancellation);

/// <param name="Latest">Yalnızca kurulu olandan yeniyse doludur.</param>
public record UpdateDto(string Current, string? Latest, string DownloadPage);

/// <summary>
/// Günde bir kez yeni sürüm var mı diye bakar. Programın internete çıktığı tek yer burasıdır; işletmeye ait bilgi
/// gönderilmez. İnternet yoksa sessizce sonra dener.
/// </summary>
public class UpdateChecker(FindLatestRelease findLatest, TimeProvider time) : BackgroundService
{
    private const string Repository = "D3XSIM/restoran-siparis";
    public const string DownloadPage = $"https://github.com/{Repository}/releases/latest";

    private static readonly TimeSpan Interval = TimeSpan.FromDays(1), RetryDelay = TimeSpan.FromHours(1);
    private static readonly Version Current = typeof(UpdateChecker).Assembly.GetName().Version!;
    private volatile Version? _latest;

    public UpdateDto Get() => new(Current.ToString(3), _latest > Current ? _latest.ToString(3) : null, DownloadPage);

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
            await Task.Delay(await CheckAsync(stopping) ? Interval : RetryDelay, time, stopping);
    }

    /// <returns>Yanıt alındıysa true.</returns>
    internal async Task<bool> CheckAsync(CancellationToken cancellation = default)
    {
        try
        {
            _latest = Parse(await findLatest(cancellation));
            return true;
        }
        catch (Exception)
        {
            // İnternet yok veya yanıt beklenmedik. Hangisi olursa olsun sipariş almayı durdurmamalı.
            return false;
        }
    }

    /// <summary>Derlemenin dört haneli sürümüyle karşılaştırılabilsin diye son hane sıfırla tamamlanır.</summary>
    private static Version? Parse(string? tag) =>
        Version.TryParse(tag?.TrimStart('v'), out var version) && version.Build >= 0
            ? new Version(version.Major, version.Minor, version.Build, 0) : null;

    public static async Task<string?> FindOnGitHubAsync(CancellationToken cancellation)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1024 * 1024 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("RestoranSiparis"); // GitHub adsız istekleri reddeder.
        using var response = await http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<JsonElement>(cancellation);
        return release.TryGetProperty("tag_name", out var tag) ? tag.GetString() : null;
    }
}
