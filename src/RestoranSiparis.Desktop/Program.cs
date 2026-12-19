using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using RestoranSiparis.Server;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Desktop;

public static class Program
{
    private const string Title = "Restoran Sipariş";

    [STAThread]
    public static int Main(string[] args)
    {
        LaunchOptions options;
        try
        {
            options = LaunchOptions.Parse(args);
        }
        catch (ArgumentException e)
        {
            return Fail(e.Message, args.Contains("--headless"));
        }
        return options.Headless ? RunHeadless(options).GetAwaiter().GetResult() : RunWindow(options);
    }

    private static async Task<int> RunHeadless(LaunchOptions options)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            await using var host = await ServerHost.StartAsync(ServerOptionsFor(options));
            Console.WriteLine($"Kasa bağlantısı: {await host.CreateTillLinkAsync()}");
            await host.WaitForShutdownAsync();
            return 0;
        }
        catch (Exception e) when (Explain(e, options) is { } message)
        {
            return Fail(message, headless: true);
        }
    }

    private static int RunWindow(LaunchOptions options)
    {
        // Aynı veri klasörü için ikinci pencere açılmaz; var olan öne gelir.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(options.DataDirectory.ToUpperInvariant())))[..16];
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\RestoranSiparis-{key}", out var isFirst);
        if (!isFirst)
        {
            showSignal.Set();
            return 0;
        }

        ServerHost host;
        try
        {
            host = Task.Run(() => ServerHost.StartAsync(ServerOptionsFor(options))).GetAwaiter().GetResult();
        }
        catch (Exception e) when (Explain(e, options) is { } message)
        {
            return Fail(message, headless: false);
        }

        try
        {
            KeepComputerAwake();
            var link = Task.Run(host.CreateTillLinkAsync).GetAwaiter().GetResult();
            var app = new Application();
            var window = new MainWindow(host.LocalUrl, link, options.WebViewDirectory);
            var errors = new ErrorLog(new DataPaths(options.DataDirectory));
            app.DispatcherUnhandledException += (_, e) =>
            {
                errors.Write("Pencere", e.Exception);
                e.Handled = true;
                MessageBox.Show("Beklenmeyen bir hata oluştu. Ayrıntılar hata.log dosyasına yazıldı.", Title, MessageBoxButton.OK, MessageBoxImage.Error);
            };
            app.SessionEnding += (_, _) => window.CloseWithoutAsking();

            var registration = ThreadPool.RegisterWaitForSingleObject(showSignal,
                (_, _) => app.Dispatcher.BeginInvoke(window.BringToFront), null, Timeout.Infinite, executeOnlyOnce: false);
            app.Run(window);
            registration.Unregister(null);
            return 0;
        }
        finally
        {
            Task.Run(async () => await host.DisposeAsync()).Wait(TimeSpan.FromSeconds(10));
        }
    }

    private static ServerOptions ServerOptionsFor(LaunchOptions options) => new(options.DataDirectory) { Port = options.Port, LoopbackOnly = options.LocalOnly, Printer = new WindowsPrinter() };

    /// <summary>Kullanıcının düzeltebileceği başlatma hatalarını açıklar; diğerleri için null döner.</summary>
    private static string? Explain(Exception e, LaunchOptions options)
    {
        if (e is IOException && e.InnerException is not null || e is SocketException)
        {
            return $"{options.Port} numaralı bağlantı noktası kullanılıyor. Programın başka bir Windows oturumunda açık olmadığını kontrol edin.\n\n" +
                   $"Başka bir program kullanıyorsa {Path.Combine(options.DataDirectory, LaunchOptions.SettingsFile)} dosyasına {{ \"port\": 5081 }} yazıp yeniden deneyin.";
        }
        if (e is UnauthorizedAccessException) return $"Veri klasörüne yazılamıyor:\n{options.DataDirectory}";
        return e is IOException ? $"Veri klasörü kullanılamıyor:\n{e.Message}" : null;
    }

    private static int Fail(string message, bool headless)
    {
        if (headless) Console.Error.WriteLine(message);
        else MessageBox.Show(message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        return 1;
    }

    /// <summary>Bilgisayar uyursa telefonların bağlantısı kopar; program açıkken uykuya geçişi engeller.</summary>
    private static void KeepComputerAwake()
    {
        const uint continuous = 0x80000000, systemRequired = 0x00000001;
        SetThreadExecutionState(continuous | systemRequired);
    }

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
}
