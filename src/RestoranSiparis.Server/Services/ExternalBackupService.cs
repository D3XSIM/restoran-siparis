using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

/// <param name="Root">Boşsa kopyalama kapatılır.</param>
public record ExternalBackupRequest(string? Root);

/// <param name="Current">Yedek belleği şu an takılıysa yeri, değilse boş.</param>
public record ExternalBackupDto(List<BackupDrive> Drives, bool IsOn, string? Current, long? CopiedAt);

/// <summary>Bilgisayar bozulursa veriler kaybolmasın diye yedeği USB belleğe de yazar.</summary>
public class ExternalBackupService(AppDb db, BackupService backups, FindBackupDrives findDrives, TimeProvider time)
{
    /// <summary>Windows belleğe her takılışta başka bir harf verebilir; bellek bu klasörden tanınır.</summary>
    public const string FolderName = "RestoranSiparis-Yedek";

    /// <summary>Bakım yarım saatte bir çalıştığı için yedek aşağı yukarı saatte bir yenilenir.</summary>
    private static readonly long Interval = (long)TimeSpan.FromMinutes(45).TotalMilliseconds;

    private long Now => time.GetUtcNow().ToUnixTimeMilliseconds();

    public async Task<ExternalBackupDto> GetAsync() => Describe(await db.GetBusinessAsync(), findDrives());

    public async Task<ExternalBackupDto> SelectAsync(ExternalBackupRequest request)
    {
        var business = await db.GetBusinessAsync();
        var drives = findDrives();
        if (string.IsNullOrEmpty(request.Root))
        {
            business.BackupDrive = null;
            business.BackupCopiedAt = null;
        }
        else
        {
            var drive = drives.Find(d => d.Root == request.Root) ?? throw AppException.NotFound("Bellek bulunamadı. Çıkarıp yeniden takın.");
            try
            {
                Directory.CreateDirectory(FolderOn(drive));
                await backups.WriteDailyToAsync(FolderOn(drive));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw AppException.Conflict($"{drive.Name} üzerine yazılamadı. Dolu veya yazmaya karşı korumalı olabilir.");
            }
            business.BackupDrive = drive.Root;
            business.BackupCopiedAt = Now;
        }
        await db.SaveChangesAsync();
        return Describe(business, drives);
    }

    /// <summary>Bellek takılı değilse sessizce bekler; admin paneli son kopyanın eskidiğini gösterir.</summary>
    public async Task CopyIfDueAsync()
    {
        var business = await db.GetBusinessAsync();
        if (business.BackupDrive is null || Now - business.BackupCopiedAt < Interval) return;
        if (FindCurrent(business, findDrives()) is not { } drive) return;
        await backups.WriteDailyToAsync(FolderOn(drive));
        business.BackupDrive = drive.Root;
        business.BackupCopiedAt = Now;
        await db.SaveChangesAsync();
    }

    private static ExternalBackupDto Describe(Business business, List<BackupDrive> drives) =>
        new(drives, business.BackupDrive is not null, FindCurrent(business, drives)?.Root, business.BackupCopiedAt);

    private static BackupDrive? FindCurrent(Business business, List<BackupDrive> drives) =>
        business.BackupDrive is null ? null : drives
            .Where(d => Directory.Exists(FolderOn(d)))
            .OrderByDescending(d => d.Root == business.BackupDrive).FirstOrDefault();

    private static string FolderOn(BackupDrive drive) => Path.Combine(drive.Root, FolderName);
}
