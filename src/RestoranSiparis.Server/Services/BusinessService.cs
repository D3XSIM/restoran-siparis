using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Security;

namespace RestoranSiparis.Server.Services;

public record SetupRequest(string? BusinessName, string? Password, int TableCount, bool SampleMenu);
public record SetupResult(string RecoveryCode, string AdminToken);
public record LoginRequest(string? Password);
public record RecoverRequest(string? RecoveryCode, string? NewPassword);
public record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
public record AppearanceRequest(
    string? Name, ThemeMode Theme, string? AccentColor, string? BackgroundColor, string? BackgroundImage,
    string? Logo, int FontScale, string? Currency, string? TableColor = null, CornerStyle Corners = CornerStyle.Normal);

/// <summary>İlk kurulum, admin şifresi ve görünüm ayarları.</summary>
public class BusinessService(AppDb db, FloorService floor, MediaService media, AdminSessions sessions, LiveNotifier live)
{
    public async Task<AppearanceDto> GetAppearanceAsync() => AppearanceDto.From(await db.GetBusinessAsync());

    public async Task<SetupResult> SetupAsync(SetupRequest request, Device device)
    {
        var name = Guard.Text(request.BusinessName, "İşletme adı", 60);
        var passwordHash = Secrets.HashPassword(ValidPassword(request.Password));
        Guard.Range(request.TableCount, "Masa sayısı", 1, 100);
        var recoveryCode = Secrets.NewRecoveryCode();

        await db.InTransactionAsync(async () =>
        {
            var business = await db.GetBusinessAsync();
            if (business.SetupDone) throw AppException.Conflict("Kurulum zaten yapılmış.");
            business.Name = name;
            business.PasswordHash = passwordHash;
            business.RecoveryHash = HashRecovery(recoveryCode);
            business.SetupDone = true;

            var section = new Section { Name = "Salon", SortOrder = 1 };
            db.Sections.Add(section);
            await db.SaveChangesAsync();
            await floor.AddNumberedTablesAsync(section.Id, request.TableCount);
            if (request.SampleMenu) db.Categories.AddRange(SampleMenu.Create());
            await db.SaveChangesAsync();
        });
        await live.ChangedAsync(Topics.All);
        return new(recoveryCode, sessions.Open(device.Id));
    }

    public async Task<string> LoginAsync(LoginRequest request, Device device)
    {
        var business = await GetReadyBusinessAsync();
        sessions.Attempt(() => Secrets.VerifyPassword(request.Password ?? "", business.PasswordHash), "Şifre yanlış.");
        return sessions.Open(device.Id);
    }

    /// <summary>Kurtarma koduyla yeni şifre belirler. Kullanılan kod geçersiz olur, yenisi üretilir.</summary>
    public async Task<SetupResult> RecoverAsync(RecoverRequest request, Device device)
    {
        var newHash = Secrets.HashPassword(ValidPassword(request.NewPassword));
        var business = await GetReadyBusinessAsync();
        var code = Secrets.NormalizeRecoveryCode(request.RecoveryCode);
        sessions.Attempt(() => Secrets.VerifyPassword(code, business.RecoveryHash), "Kurtarma kodu yanlış.");

        var newCode = Secrets.NewRecoveryCode();
        business.PasswordHash = newHash;
        business.RecoveryHash = HashRecovery(newCode);
        await db.SaveChangesAsync();
        sessions.CloseAll();
        return new(newCode, sessions.Open(device.Id));
    }

    /// <returns>Yeni admin oturumu; eski oturumların hepsi kapanır.</returns>
    public async Task<string> ChangePasswordAsync(ChangePasswordRequest request, Device device)
    {
        var newHash = Secrets.HashPassword(ValidPassword(request.NewPassword));
        var business = await GetReadyBusinessAsync();
        sessions.Attempt(() => Secrets.VerifyPassword(request.CurrentPassword ?? "", business.PasswordHash), "Mevcut şifre yanlış.");
        business.PasswordHash = newHash;
        await db.SaveChangesAsync();
        sessions.CloseAll();
        return sessions.Open(device.Id);
    }

    public async Task SaveAppearanceAsync(AppearanceRequest request)
    {
        if (!Enum.IsDefined(request.Theme)) throw AppException.BadRequest("Tema geçerli değil.");
        if (!Enum.IsDefined(request.Corners)) throw AppException.BadRequest("Köşe biçimi geçerli değil.");
        var name = Guard.Text(request.Name, "İşletme adı", 60);
        var accent = Guard.Color(request.AccentColor, "Vurgu rengi");
        var background = request.BackgroundColor is null ? null : Guard.Color(request.BackgroundColor, "Arka plan rengi");
        var tableColor = request.TableColor is null ? null : Guard.Color(request.TableColor, "Dolu masa rengi");
        var currency = Guard.Text(request.Currency, "Para birimi", 4);
        Guard.Range(request.FontScale, "Yazı boyutu", 85, 140);
        media.EnsureExists(request.Logo);
        media.EnsureExists(request.BackgroundImage);

        var business = await db.GetBusinessAsync();
        business.Name = name;
        business.Theme = request.Theme;
        business.AccentColor = accent;
        business.BackgroundColor = background;
        business.BackgroundImage = request.BackgroundImage;
        business.Logo = request.Logo;
        business.FontScale = request.FontScale;
        business.Currency = currency;
        business.TableColor = tableColor;
        business.Corners = request.Corners;
        await db.SaveChangesAsync();
        await live.ChangedAsync(Topics.Appearance);
    }

    private async Task<Business> GetReadyBusinessAsync()
    {
        var business = await db.GetBusinessAsync();
        return business.SetupDone ? business : throw AppException.Conflict("Önce kurulumu tamamlayın.");
    }

    private static string HashRecovery(string code) => Secrets.HashPassword(Secrets.NormalizeRecoveryCode(code));

    private static string ValidPassword(string? password)
    {
        if (password is null || password.Length < 6) throw AppException.BadRequest("Şifre en az 6 karakter olmalı.");
        if (password.Length > 128) throw AppException.BadRequest("Şifre en fazla 128 karakter olabilir.");
        return password;
    }
}
