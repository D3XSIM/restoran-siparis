using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

/// <summary>Yedek = veritabanının tutarlı kopyası + görseller, tek zip dosyasında.</summary>
public partial class BackupService(DataPaths paths, RequestGate gate, LiveNotifier live, TimeProvider time)
{
    public const int DailyBackupsToKeep = 14;
    public const long MaxUploadBytes = 512L * 1024 * 1024;
    private const long MaxExtractedBytes = 2L * 1024 * 1024 * 1024;
    private const string DatabaseEntry = "restoran.db";
    private const string MediaFolder = "gorseller/";
    private const string DailyPrefix = "gunluk-";

    public List<BackupDto> GetAll() =>
        [.. new DirectoryInfo(paths.Backups).EnumerateFiles("*.zip")
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => new BackupDto(f.Name, f.Length, new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds()))];

    public Task<string> CreateManualAsync() => CreateAsync($"elle-{time.GetLocalNow():yyyy-MM-dd-HHmmss}.zip");

    public Task<string> CreateBeforeUpgradeAsync() => CreateAsync($"guncelleme-oncesi-{time.GetLocalNow():yyyy-MM-dd-HHmmss}.zip");

    public async Task EnsureDailyAsync()
    {
        var name = $"{DailyPrefix}{time.GetLocalNow():yyyy-MM-dd}.zip";
        if (File.Exists(Path.Combine(paths.Backups, name))) return;
        await CreateAsync(name);
        DeleteOutdated(paths.Backups);
    }

    /// <summary>Günün yedeğini başka bir diske yazar; aynı gün yeniden çağrılırsa dosya güncel hâliyle değişir.</summary>
    public async Task WriteDailyToAsync(string folder)
    {
        using var work = new TempFolder(paths.Root);
        var zip = await WriteZipAsync(work);
        // Bellek yazarken çıkarılırsa önceki yedek bozulmasın: önce yarım dosya, bitince asıl adı.
        var draft = Path.Combine(folder, "yarim.tmp");
        await using (var source = File.OpenRead(zip))
        await using (var target = File.Create(draft))
        {
            await source.CopyToAsync(target);
            target.Flush(flushToDisk: true);
        }
        File.Move(draft, Path.Combine(folder, $"{DailyPrefix}{time.GetLocalNow():yyyy-MM-dd}.zip"), overwrite: true);
        DeleteOutdated(folder);
    }

    private static void DeleteOutdated(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles($"{DailyPrefix}*.zip")
            .OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(DailyBackupsToKeep).ToList()
            .ForEach(f => f.Delete());

    public string PathOf(string name)
    {
        var path = Path.Combine(paths.Backups, name);
        return BackupName().IsMatch(name) && File.Exists(path) ? path : throw AppException.NotFound("Yedek bulunamadı.");
    }

    private async Task<string> CreateAsync(string name)
    {
        using var work = new TempFolder(paths.Root);
        // Yarım kalan bir yedek geçerli görünmesin diye önce geçici dosyaya yazılır.
        File.Move(await WriteZipAsync(work), Path.Combine(paths.Backups, name), overwrite: true);
        return name;
    }

    private async Task<string> WriteZipAsync(TempFolder work)
    {
        var copy = Path.Combine(work.Path, DatabaseEntry);
        await using (var source = new SqliteConnection(paths.ConnectionString))
        await using (var target = new SqliteConnection(DataPaths.ConnectionStringFor(copy, pooling: false)))
        {
            await source.OpenAsync();
            await target.OpenAsync();
            source.BackupDatabase(target);
            await UseSingleFileAsync(target);
        }

        var draft = Path.Combine(work.Path, "yedek.zip");
        using (var zip = ZipFile.Open(draft, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(copy, DatabaseEntry);
            foreach (var file in Directory.EnumerateFiles(paths.Uploads))
                zip.CreateEntryFromFile(file, MediaFolder + Path.GetFileName(file), CompressionLevel.NoCompression);
        }
        return draft;
    }

    /// <summary>
    /// Menü, masalar, siparişler ve görünümü yedekten alır. Admin şifresi, eşleşmiş cihazlar ve yedek belleği bugünkü hâliyle kalır;
    /// böylece eski bir yedek, kaldırılmış bir telefona yeniden erişim vermez.
    /// </summary>
    public async Task RestoreAsync(string zipPath)
    {
        using var work = new TempFolder(paths.Root);
        var restored = Path.Combine(work.Path, DatabaseEntry);
        var media = Extract(zipPath, work.Path);
        await PrepareAsync(restored);

        using (await gate.CloseAsync(TimeSpan.FromSeconds(15)))
        {
            await CreateAsync($"geri-yukleme-oncesi-{time.GetLocalNow():yyyy-MM-dd-HHmmss}.zip");
            await KeepCurrentAccessAsync(restored);
            foreach (var file in media)
                File.Copy(file, Path.Combine(paths.Uploads, Path.GetFileName(file)), overwrite: true);

            await using var source = new SqliteConnection(DataPaths.ConnectionStringFor(restored, pooling: false));
            await using var target = new SqliteConnection(DataPaths.ConnectionStringFor(paths.Database, pooling: false));
            await source.OpenAsync();
            await target.OpenAsync();
            await ExecuteAsync(target, "PRAGMA busy_timeout = 15000");
            source.BackupDatabase(target);
        }
        await live.ChangedAsync(Topics.All);
    }

    private static List<string> Extract(string zipPath, string folder)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.Entries.Sum(e => e.Length) > MaxExtractedBytes) throw AppException.BadRequest("Yedek dosyası çok büyük.");
            var database = zip.GetEntry(DatabaseEntry) ?? throw AppException.BadRequest("Bu dosya bir Restoran Sipariş yedeği değil.");
            database.ExtractToFile(Path.Combine(folder, DatabaseEntry));

            var media = new List<string>();
            foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith(MediaFolder, StringComparison.Ordinal)))
            {
                // Dosya adı kalıba uymuyorsa atlanır; böylece zip içinden başka klasöre dosya yazılamaz.
                var name = entry.FullName[MediaFolder.Length..];
                if (!MediaService.IsValidName(name)) continue;
                var path = Path.Combine(folder, name);
                entry.ExtractToFile(path);
                media.Add(path);
            }
            return media;
        }
        catch (InvalidDataException)
        {
            throw AppException.BadRequest("Yedek dosyası bozuk veya zip biçiminde değil.");
        }
    }

    /// <summary>Yedeği doğrular ve eski sürümden kalmışsa bugünkü tablo yapısına yükseltir. Canlı veriye dokunmaz.</summary>
    private static async Task PrepareAsync(string file)
    {
        try
        {
            await using var db = Open(file);
            await db.Database.OpenConnectionAsync();
            var check = await db.Database.SqlQueryRaw<string>("SELECT integrity_check AS Value FROM pragma_integrity_check").ToListAsync();
            if (check is not ["ok"]) throw AppException.BadRequest("Yedekteki veritabanı bozuk.");

            var known = db.Database.GetMigrations().ToHashSet();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            if (applied.Count == 0) throw AppException.BadRequest("Bu dosya bir Restoran Sipariş yedeği değil.");
            if (applied.Any(m => !known.Contains(m)))
                throw AppException.BadRequest("Yedek, programın daha yeni bir sürümüyle alınmış. Önce programı güncelleyin.");
            await db.Database.MigrateAsync();
            if (!await db.Businesses.AnyAsync()) throw AppException.BadRequest("Yedekte işletme bilgisi yok.");
        }
        catch (SqliteException)
        {
            throw AppException.BadRequest("Yedekteki veritabanı okunamadı.");
        }
    }

    private async Task KeepCurrentAccessAsync(string restoredFile)
    {
        await using var current = Open(paths.Database);
        await using var restored = Open(restoredFile);
        var now = await current.Businesses.AsNoTracking().SingleAsync();
        var old = await restored.Businesses.SingleAsync();
        old.PasswordHash = now.PasswordHash;
        old.RecoveryHash = now.RecoveryHash;
        old.SetupDone = now.SetupDone;
        old.BackupDrive = now.BackupDrive;
        old.BackupCopiedAt = now.BackupCopiedAt;
        old.KitchenPrinter = now.KitchenPrinter;
        old.BillPrinter = now.BillPrinter;
        await restored.SaveChangesAsync();
        await restored.PrintJobs.ExecuteDeleteAsync(); // Yedeğin alındığı günden kalan fişler basılmasın.
        await restored.Devices.ExecuteDeleteAsync();
        restored.Devices.AddRange(await current.Devices.AsNoTracking().ToListAsync());
        await restored.SaveChangesAsync();
        await restored.Database.OpenConnectionAsync();
        await UseSingleFileAsync((SqliteConnection)restored.Database.GetDbConnection());
    }

    private static AppDb Open(string file) =>
        new(new DbContextOptionsBuilder<AppDb>().UseSqlite(DataPaths.ConnectionStringFor(file, pooling: false)).Options);

    private static Task UseSingleFileAsync(SqliteConnection connection) => ExecuteAsync(connection, "PRAGMA journal_mode = DELETE");

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    [GeneratedRegex(@"^[a-z0-9-]+\.zip$")]
    private static partial Regex BackupName();
}
