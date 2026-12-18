using System.Net;
using System.Net.Http.Json;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class ExternalBackupTests
{
    private const string Url = "/api/admin/backups/external";

    /// <summary>USB bellek yerine geçen klasör; test klasörüyle birlikte silinir.</summary>
    private static BackupDrive PlugIn(TestRestaurant r, string name)
    {
        var root = Directory.CreateDirectory(Path.Combine(r.Folder, name)).FullName;
        var drive = new BackupDrive(root, name);
        r.Drives.Add(drive);
        return drive;
    }

    private static string[] FilesOn(BackupDrive drive) => Directory.GetFiles(Path.Combine(drive.Root, ExternalBackupService.FolderName));

    private static async Task<ExternalBackupDto> SelectAsync(TestRestaurant r, string? root)
    {
        var response = await r.Till.PutAsJsonAsync(Url, new ExternalBackupRequest(root), TestRestaurant.Json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ExternalBackupDto>(TestRestaurant.Json))!;
    }

    private static Task TickAsync(TestRestaurant r) => r.UseAsync<ExternalBackupService>(s => s.CopyIfDueAsync());

    [Fact]
    public async Task Backup_is_copied_at_once_and_refreshed_about_every_hour()
    {
        await using var r = await TestRestaurant.OpenAsync();
        Assert.False((await r.Till.GetOk<ExternalBackupDto>(Url)).IsOn);
        var usb = PlugIn(r, "usb");
        await TickAsync(r);
        Assert.False(Directory.Exists(Path.Combine(usb.Root, ExternalBackupService.FolderName)));

        var state = await SelectAsync(r, usb.Root);
        Assert.Equal((true, usb.Root), (state.IsOn, state.Current));
        await r.AddProductAsync("Çay", 3000);
        await TickAsync(r);
        Assert.Equal(state.CopiedAt, (await r.Till.GetOk<ExternalBackupDto>(Url)).CopiedAt);

        r.Time.Advance(TimeSpan.FromHours(1));
        await TickAsync(r);
        await r.LoginAsync();
        Assert.True((await r.Till.GetOk<ExternalBackupDto>(Url)).CopiedAt > state.CopiedAt);

        // Bellekteki son dosya başka bir bilgisayarda açılabilir ve sonradan eklenen ürünü içerir.
        await using var other = await TestRestaurant.OpenAsync();
        using var form = new MultipartFormDataContent { { new ByteArrayContent(await File.ReadAllBytesAsync(FilesOn(usb).Max()!)), "file", "yedek.zip" } };
        Assert.Equal(HttpStatusCode.OK, (await other.Till.PostAsync("/api/admin/restore", form)).StatusCode);
        Assert.Equal(3000, (await other.ProductAsync("Çay")).Price);
        Assert.False((await other.Till.GetOk<ExternalBackupDto>(Url)).IsOn);
    }

    [Fact]
    public async Task Drive_is_recognised_under_another_letter_and_waited_for_when_missing()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var usb = PlugIn(r, "usb");
        await SelectAsync(r, usb.Root);

        r.Drives.Clear();
        r.Time.Advance(TimeSpan.FromDays(1));
        await TickAsync(r);
        await r.LoginAsync();
        var missing = await r.Till.GetOk<ExternalBackupDto>(Url);
        Assert.Equal((true, (string?)null), (missing.IsOn, missing.Current));
        Assert.Single(FilesOn(usb));

        PlugIn(r, "baska-bellek");
        var moved = new BackupDrive(Path.Combine(r.Folder, "usb-yeni-harf"), "usb");
        Directory.Move(usb.Root, moved.Root);
        r.Drives.Add(moved);
        await TickAsync(r);
        Assert.Equal(moved.Root, (await r.Till.GetOk<ExternalBackupDto>(Url)).Current);
        Assert.Equal(2, FilesOn(moved).Length);
        Assert.False(Directory.Exists(Path.Combine(r.Folder, "baska-bellek", ExternalBackupService.FolderName)));
    }

    [Fact]
    public async Task Old_copies_are_pruned_but_other_files_on_the_drive_are_kept()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var usb = PlugIn(r, "usb");
        await SelectAsync(r, usb.Root);
        var note = Path.Combine(usb.Root, ExternalBackupService.FolderName, "not.txt");
        await File.WriteAllTextAsync(note, "kalsın");
        for (var day = 0; day < BackupService.DailyBackupsToKeep + 2; day++)
        {
            r.Time.Advance(TimeSpan.FromDays(1));
            await TickAsync(r);
        }
        Assert.True(File.Exists(note));
        Assert.Equal(BackupService.DailyBackupsToKeep + 1, FilesOn(usb).Length);
    }

    [Fact]
    public async Task Unknown_or_unwritable_drive_is_refused_and_not_remembered()
    {
        await using var r = await TestRestaurant.OpenAsync();
        Task<HttpResponseMessage> Select(string root) => r.Till.PutAsJsonAsync(Url, new ExternalBackupRequest(root), TestRestaurant.Json);
        await Select(r.Folder).ShouldFail(HttpStatusCode.NotFound);

        var usb = PlugIn(r, "usb");
        // Aynı adda bir dosya varken klasör açılamaz.
        await File.WriteAllTextAsync(Path.Combine(usb.Root, ExternalBackupService.FolderName), "");
        await Select(usb.Root).ShouldFail(HttpStatusCode.Conflict, "yazılamadı");
        Assert.False((await r.Till.GetOk<ExternalBackupDto>(Url)).IsOn);
    }

    [Fact]
    public async Task Copying_can_be_turned_off()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var usb = PlugIn(r, "usb");
        await SelectAsync(r, usb.Root);
        Assert.False((await SelectAsync(r, "")).IsOn);
        r.Time.Advance(TimeSpan.FromDays(1));
        await TickAsync(r);
        Assert.Single(FilesOn(usb));
    }
}
