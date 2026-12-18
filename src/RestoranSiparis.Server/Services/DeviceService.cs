using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using QRCoder;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Security;

namespace RestoranSiparis.Server.Services;

public record PairRequest(string? Code, string? DeviceName);
public record PairResult(string Token);
public record PairingRequest(DeviceRole Role, string? Address);
public record PairingDto(string Url, string QrImage, long ExpiresAt);
public record RenameRequest(string? Name);
public record QrDto(string Url, string QrImage);
public record NetworkDto(List<string> Addresses, int Port);

/// <summary>Telefon, mutfak ekranı ve kasaların eşleştirilmesi.</summary>
public class DeviceService(AppDb db, PairingService pairing, ServerAddress address, LiveNotifier live, TimeProvider time)
{
    private long Now => time.GetUtcNow().ToUnixTimeMilliseconds();

    /// <summary>Kasa penceresi için her açılışta yeni jeton üretir; eskisi geçersiz olur.</summary>
    public async Task<string> IssueLocalTillTokenAsync()
    {
        var token = Secrets.NewToken();
        var device = await db.Devices.FirstOrDefaultAsync(d => d.IsLocal);
        if (device is null)
        {
            device = new Device { Name = "Kasa", Role = DeviceRole.Till, IsLocal = true, CreatedAt = Now };
            db.Devices.Add(device);
        }
        device.TokenHash = Secrets.HashToken(token);
        device.LastSeenAt = Now;
        await db.SaveChangesAsync();
        return token;
    }

    public NetworkDto GetNetwork() => new(ServerAddress.LocalAddresses(), address.Port);

    public PairingDto CreatePairing(PairingRequest request)
    {
        if (!Enum.IsDefined(request.Role)) throw AppException.BadRequest("Cihaz türü geçerli değil.");
        EnsureLocal(request.Address);
        var (code, expiresAt) = pairing.Create(request.Role);
        // Kod # işaretinden sonra durur; tarayıcı bu kısmı sunucuya yollamaz, kayıtlara da düşmez.
        var qr = CreateQr(request.Address, $"#pair={code}", 10);
        return new(qr.Url, qr.QrImage, expiresAt.ToUnixTimeMilliseconds());
    }

    /// <summary>Masalara konacak menü kodu. Süresi dolmaz; baskıda net çıksın diye büyüktür.</summary>
    public QrDto CreateMenuQr(string? localAddress)
    {
        EnsureLocal(localAddress);
        return CreateQr(localAddress, "#/menu", 30);
    }

    private static void EnsureLocal([NotNull] string? localAddress)
    {
        if (localAddress is null || !ServerAddress.LocalAddresses().Contains(localAddress))
            throw AppException.BadRequest("Ağ adresi bulunamadı. Bilgisayarın Wi-Fi veya kabloyla ağa bağlı olduğunu kontrol edin.");
    }

    private QrDto CreateQr(string localAddress, string hash, int pixelsPerModule)
    {
        var url = $"http://{localAddress}:{address.Port}/{hash}";
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule);
        return new(url, $"data:image/png;base64,{Convert.ToBase64String(png)}");
    }

    public async Task<PairResult> PairAsync(PairRequest request)
    {
        var name = Guard.Text(request.DeviceName, "Ad", 40);
        var role = pairing.Redeem(request.Code)
            ?? throw AppException.BadRequest("QR kodun süresi dolmuş veya daha önce kullanılmış. Kasadan yeni kod isteyin.");
        var token = Secrets.NewToken();
        db.Devices.Add(new Device
        {
            Name = name, Role = role, TokenHash = Secrets.HashToken(token), CreatedAt = Now, LastSeenAt = Now
        });
        await db.SaveChangesAsync();
        await live.ChangedAsync(Topics.Devices);
        return new(token);
    }

    /// <summary>Ortak kullanılan telefonda garson değişince yeni siparişler yeni adla yazılır; eskiler değişmez.</summary>
    public async Task RenameAsync(Device device, RenameRequest request)
    {
        var name = Guard.Text(request.Name, "Ad", 40);
        await db.Devices.Where(d => d.Id == device.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.Name, name));
        await live.ChangedAsync(Topics.Devices);
    }

    public async Task<List<DeviceDto>> GetAllAsync() =>
        await db.Devices.AsNoTracking().OrderByDescending(d => d.IsLocal).ThenBy(d => d.Id)
            .Select(d => new DeviceDto(d.Id, d.Name, d.Role, d.IsLocal, d.CreatedAt, d.LastSeenAt)).ToListAsync();

    public async Task RemoveAsync(int id)
    {
        var device = await db.Devices.FindAsync(id) ?? throw AppException.NotFound("Cihaz bulunamadı.");
        if (device.IsLocal) throw AppException.Conflict("Programın çalıştığı bilgisayar kaldırılamaz.");
        db.Devices.Remove(device);
        await db.SaveChangesAsync();
        await live.ChangedAsync(Topics.Devices);
    }
}
