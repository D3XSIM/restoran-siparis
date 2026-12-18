using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Security;

/// <summary>İsteği yapan cihazı belirler ve rol/admin kontrollerini uygular.</summary>
public static class Access
{
    public const string AdminHeader = "X-Admin-Token";
    /// <summary>Arayüz bu durum koduyla "admin şifresini yeniden sor" ekranını açar.</summary>
    public const int AdminRequiredStatus = 440;
    private const string DeviceKey = "device";
    private static readonly long SeenInterval = (long)TimeSpan.FromMinutes(1).TotalMilliseconds;

    public static Device Device(this HttpContext context) =>
        context.Items[DeviceKey] as Device ?? throw AppException.Unauthorized("Bu cihaz eşleştirilmemiş.");

    public static async Task IdentifyDevice(HttpContext context, RequestDelegate next)
    {
        var token = ReadToken(context.Request);
        if (token is not null)
        {
            var db = context.RequestServices.GetRequiredService<AppDb>();
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().ToUnixTimeMilliseconds();
            var hash = Secrets.HashToken(token);
            var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.TokenHash == hash);
            if (device is not null)
            {
                context.Items[DeviceKey] = device;
                if (now - device.LastSeenAt > SeenInterval)
                    await db.Devices.Where(d => d.Id == device.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.LastSeenAt, now));
            }
        }
        if (context.Request.Path.StartsWithSegments("/hub")) context.Device();
        await next(context);
    }

    public static TBuilder AllowRoles<TBuilder>(this TBuilder builder, params DeviceRole[] roles)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter<TBuilder>(async (context, next) =>
        {
            if (!roles.Contains(context.HttpContext.Device().Role))
                throw AppException.Forbidden("Bu cihazın bu işlem için yetkisi yok.");
            return await next(context);
        });

    public static TBuilder RequireAdmin<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.AllowRoles(DeviceRole.Till).AddEndpointFilter<TBuilder>(async (context, next) =>
        {
            var http = context.HttpContext;
            var sessions = http.RequestServices.GetRequiredService<AdminSessions>();
            if (!sessions.Touch(http.Request.Headers[AdminHeader], http.Device().Id))
                throw new AppException(AdminRequiredStatus, "Admin oturumu kapalı. Şifreyi yeniden girin.");
            return await next(context);
        });

    private static string? ReadToken(HttpRequest request)
    {
        const string prefix = "Bearer ";
        var header = request.Headers.Authorization.ToString();
        if (header.StartsWith(prefix, StringComparison.Ordinal)) return header[prefix.Length..];
        // Tarayıcılar WebSocket bağlantısına başlık ekleyemediği için SignalR jetonu adresle yollar.
        return request.Path.StartsWithSegments("/hub") ? request.Query["access_token"].FirstOrDefault() : null;
    }
}
