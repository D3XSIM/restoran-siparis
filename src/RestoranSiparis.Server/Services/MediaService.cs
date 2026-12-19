using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

/// <summary>Logo, arka plan ve ürün görselleri.</summary>
public partial class MediaService(DataPaths paths)
{
    private const long MaxBytes = 8 * 1024 * 1024;

    public async Task<string> SaveAsync(IFormFile file)
    {
        if (file.Length is 0 or > MaxBytes) throw AppException.BadRequest("Görsel en fazla 8 MB olabilir.");
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        var bytes = buffer.ToArray();
        // Dosya adına değil içeriğe bakılır. SVG, içinde kod taşıyabildiği için kabul edilmez.
        var extension = DetectExtension(bytes) ?? throw AppException.BadRequest("Yalnızca PNG, JPG veya WebP görsel yüklenebilir.");
        var name = $"{Guid.NewGuid():N}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(paths.Uploads, name), bytes);
        return name;
    }

    public void EnsureExists(string? name)
    {
        if (name is null) return;
        if (!IsValidName(name) || !File.Exists(Path.Combine(paths.Uploads, name)))
            throw AppException.BadRequest("Görsel bulunamadı. Yeniden yükleyin.");
    }

    /// <returns>Görselin içeriği; dosya yoksa null.</returns>
    public async Task<byte[]?> ReadAsync(string name)
    {
        var path = Path.Combine(paths.Uploads, name);
        return IsValidName(name) && File.Exists(path) ? await File.ReadAllBytesAsync(path) : null;
    }

    public static bool IsValidName(string name) => MediaName().IsMatch(name);

    internal static string? DetectExtension(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        ReadOnlySpan<byte> jpg = [0xFF, 0xD8, 0xFF];
        if (bytes.StartsWith(png)) return ".png";
        if (bytes.StartsWith(jpg)) return ".jpg";
        if (bytes.Length > 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8)) return ".webp";
        return null;
    }

    /// <summary>Hiçbir yerde kullanılmayan eski görselleri siler. Yeni yüklenip henüz kaydedilmemiş olanlara dokunmaz.</summary>
    public async Task DeleteUnusedAsync(AppDb db)
    {
        var used = (await db.Products.Where(p => p.Image != null).Select(p => p.Image!).ToListAsync()).ToHashSet();
        var business = await db.GetBusinessAsync();
        if (business.Logo is not null) used.Add(business.Logo);
        if (business.BackgroundImage is not null) used.Add(business.BackgroundImage);

        foreach (var file in new DirectoryInfo(paths.Uploads).EnumerateFiles())
            if (IsValidName(file.Name) && !used.Contains(file.Name) && file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1))
                file.Delete();
    }

    [GeneratedRegex(@"^[0-9a-f]{32}\.(png|jpg|webp)$")]
    private static partial Regex MediaName();
}
