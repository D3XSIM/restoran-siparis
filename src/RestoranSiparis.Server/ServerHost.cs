using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RestoranSiparis.Server.Api;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Security;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Server;

public record ServerOptions(string DataDirectory)
{
    public int Port { get; init; } = DefaultPort;
    /// <summary>Derlenmiş arayüz dosyalarının klasörü.</summary>
    public string WebRoot { get; init; } = Path.Combine(AppContext.BaseDirectory, "wwwroot");
    /// <summary>Testlerde ağdan erişimi kapatır.</summary>
    public bool LoopbackOnly { get; init; }
    public TimeProvider Time { get; init; } = TimeProvider.System;
    public FindBackupDrives FindBackupDrives { get; init; } = BackupDrive.FindAll;
    public FindLatestRelease FindLatestRelease { get; init; } = UpdateChecker.FindOnGitHubAsync;

    public required IReceiptPrinter Printer { get; init; }

    public const int DefaultPort = 5080;
}

/// <summary>Kasa programının içinde çalışan yerel sunucu.</summary>
public sealed class ServerHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private ServerHost(WebApplication app) => _app = app;

    public IServiceProvider Services => _app.Services;
    public string LocalUrl => $"http://127.0.0.1:{_app.Services.GetRequiredService<ServerAddress>().Port}";

    public static async Task<ServerHost> StartAsync(ServerOptions options)
    {
        var paths = new DataPaths(options.DataDirectory);
        TempFolder.DeleteLeftovers(paths.Root);
        var app = Build(options, paths);
        try
        {
            await PrepareDatabaseAsync(app.Services);
            await app.StartAsync();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        var bound = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        app.Services.GetRequiredService<ServerAddress>().Port = BindingAddress.Parse(bound).Port;
        return new ServerHost(app);
    }

    /// <summary>Kasa penceresinin açacağı, bu açılışa özel bağlantı.</summary>
    public async Task<string> CreateTillLinkAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var token = await scope.ServiceProvider.GetRequiredService<DeviceService>().IssueLocalTillTokenAsync();
        return $"{LocalUrl}/#token={token}";
    }

    public Task WaitForShutdownAsync() => _app.WaitForShutdownAsync();

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private static WebApplication Build(ServerOptions options, DataPaths paths)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = "Production"
        });
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            if (options.LoopbackOnly) kestrel.Listen(IPAddress.Loopback, options.Port);
            else kestrel.ListenAnyIP(options.Port);
        });
        builder.Logging.AddSimpleConsole().SetMinimumLevel(LogLevel.Warning);

        var services = builder.Services;
        services.AddRoutingCore();
        services.AddSignalR();
        services.ConfigureHttpJsonOptions(json =>
            json.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
        services.Configure<FormOptions>(form => form.MultipartBodyLengthLimit = BackupService.MaxUploadBytes);
        services.AddDbContext<AppDb>(db => db.UseSqlite(paths.ConnectionString));

        services.AddSingleton(paths);
        services.AddSingleton(options.Time);
        services.AddSingleton(options.FindBackupDrives);
        services.AddSingleton(options.FindLatestRelease);
        services.AddSingleton(options.Printer);
        services.AddSingleton<ErrorLog>();
        services.AddSingleton<RequestGate>();
        services.AddSingleton<ServerAddress>();
        services.AddSingleton<PairingService>();
        services.AddSingleton<AdminSessions>();
        services.AddSingleton<LiveNotifier>();
        services.AddSingleton<MediaService>();
        services.AddSingleton<BackupService>();
        services.AddScoped<ExternalBackupService>();
        services.AddScoped<OrderService>();
        services.AddScoped<ReservationService>();
        services.AddScoped<PrintService>();
        services.AddScoped<ReportService>();
        services.AddScoped<MenuService>();
        services.AddScoped<FloorService>();
        services.AddScoped<BusinessService>();
        services.AddScoped<DeviceService>();
        services.AddHostedService<MaintenanceWorker>();
        services.AddSingleton<KitchenPrintWorker>();
        services.AddHostedService(provider => provider.GetRequiredService<KitchenPrintWorker>());
        services.AddSingleton<UpdateChecker>();
        services.AddHostedService(provider => provider.GetRequiredService<UpdateChecker>());

        var app = builder.Build();
        app.Use(AddSecurityHeaders);
        app.Use(HandleErrors);
        UseFiles(app, options, paths);
        app.Use(PassGate);
        app.Use(Access.IdentifyDevice);
        app.UseRouting();
        Endpoints.Map(app);
        app.MapHub<LiveHub>("/hub");
        return app;
    }

    private static void UseFiles(WebApplication app, ServerOptions options, DataPaths paths)
    {
        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = "/media",
            FileProvider = new PhysicalFileProvider(paths.Uploads),
            ContentTypeProvider = new FileExtensionContentTypeProvider(new Dictionary<string, string>
            {
                [".png"] = "image/png", [".jpg"] = "image/jpeg", [".webp"] = "image/webp"
            }),
            OnPrepareResponse = CacheForever
        });
        if (!Directory.Exists(options.WebRoot)) return;

        var web = new PhysicalFileProvider(options.WebRoot);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = web });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = web,
            OnPrepareResponse = file =>
            {
                // assets altındaki adlar içerikle değişir; index.html ise güncellemede hemen yenilenmeli.
                if (file.Context.Request.Path.StartsWithSegments("/assets")) CacheForever(file);
                else file.Context.Response.Headers.CacheControl = "no-cache";
            }
        });
    }

    private static void CacheForever(StaticFileResponseContext file) =>
        file.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";

    private static Task AddSecurityHeaders(HttpContext context, RequestDelegate next)
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers.ContentSecurityPolicy =
            "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; connect-src 'self' ws:; " +
            "object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
        if (context.Request.Path.StartsWithSegments("/api")) headers.CacheControl = "no-store";
        return next(context);
    }

    private static async Task HandleErrors(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (AppException e) when (!context.Response.HasStarted)
        {
            await WriteErrorAsync(context, e.Status, e.Message);
        }
        catch (BadHttpRequestException e) when (!context.Response.HasStarted)
        {
            await WriteErrorAsync(context, e.StatusCode, "İstek anlaşılamadı veya çok büyük.");
        }
        catch (Exception e) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            context.RequestServices.GetRequiredService<ErrorLog>().Write($"{context.Request.Method} {context.Request.Path}", e);
            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError, "Beklenmeyen bir hata oluştu. Tekrar deneyin.");
        }
    }

    private static Task WriteErrorAsync(HttpContext context, int status, string message)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { error = message });
    }

    private static async Task PassGate(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments("/api") || Endpoints.BypassesGate(context.Request.Path))
        {
            await next(context);
            return;
        }
        using var _ = context.RequestServices.GetRequiredService<RequestGate>().Enter();
        await next(context);
    }

    private static async Task PrepareDatabaseAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var isExisting = (await db.Database.GetAppliedMigrationsAsync()).Any();
        // Yeni sürüm tablo yapısını değiştirecekse önce güvenlik yedeği alınır.
        if (isExisting && (await db.Database.GetPendingMigrationsAsync()).Any())
            await scope.ServiceProvider.GetRequiredService<BackupService>().CreateBeforeUpgradeAsync();
        await db.Database.MigrateAsync();
        if (!await db.Businesses.AnyAsync())
        {
            db.Businesses.Add(new Business());
            await db.SaveChangesAsync();
        }
    }
}
