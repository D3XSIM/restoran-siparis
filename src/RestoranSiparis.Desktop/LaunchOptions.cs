using System.IO;
using System.Text.Json;
using RestoranSiparis.Server;

namespace RestoranSiparis.Desktop;

/// <summary>
/// Komut satırı: --data "klasör", --port 5081, --headless (pencere açmadan yalnızca sunucu),
/// --local (ağa kapalı, yalnızca bu bilgisayar; geliştirme için).
/// Port, veri klasöründeki ayar.json dosyasından da okunur: { "port": 5081 }
/// </summary>
public record LaunchOptions(string DataDirectory, int Port, bool Headless, bool LocalOnly, bool IsCustomData)
{
    public const string SettingsFile = "ayar.json";

    public static string DefaultDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "RestoranSiparis");

    /// <summary>Tarayıcı bileşeninin kendi dosyaları; işletme verisi değildir.</summary>
    public string WebViewDirectory => IsCustomData
        ? Path.Combine(DataDirectory, "webview")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RestoranSiparis", "WebView2");

    public static LaunchOptions Parse(string[] args)
    {
        var data = ValueOf(args, "--data");
        var directory = Path.GetFullPath(data ?? DefaultDataDirectory);
        var port = ValueOf(args, "--port") is { } text ? ParsePort(text) : PortFromSettings(directory);
        return new(directory, port, args.Contains("--headless"), args.Contains("--local"), data is not null);
    }

    private static string? ValueOf(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        if (index < 0) return null;
        return index + 1 < args.Length ? args[index + 1] : throw new ArgumentException($"{name} için değer yazılmamış.");
    }

    private static int PortFromSettings(string directory)
    {
        var file = Path.Combine(directory, SettingsFile);
        if (!File.Exists(file)) return ServerOptions.DefaultPort;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            return ParsePort(json.RootElement.GetProperty("port").ToString());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ArgumentException($"{file} okunamadı. Örnek içerik: {{ \"port\": {ServerOptions.DefaultPort} }}");
        }
    }

    private static int ParsePort(string text) =>
        int.TryParse(text, out var port) && port is >= 1024 and <= 65535
            ? port
            : throw new ArgumentException("Port 1024 ile 65535 arasında olmalı.");
}
