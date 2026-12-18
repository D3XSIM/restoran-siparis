namespace RestoranSiparis.Server.Infrastructure;

/// <param name="Root">"E:\"</param>
/// <param name="Name">Ekranda görünen ad: "KINGSTON (E:)".</param>
public record BackupDrive(string Root, string Name)
{
    /// <summary>Takılı USB bellekler ve Windows'un kurulu olduğu disk dışındaki diskler.</summary>
    public static List<BackupDrive> FindAll()
    {
        var windows = Path.GetPathRoot(Environment.SystemDirectory);
        var drives = new List<BackupDrive>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType is not (DriveType.Removable or DriveType.Fixed) || drive.Name == windows) continue;
            try
            {
                if (!drive.IsReady) continue;
                var label = drive.VolumeLabel is "" ? (drive.DriveType == DriveType.Removable ? "USB bellek" : "Disk") : drive.VolumeLabel;
                drives.Add(new(drive.Name, $"{label} ({drive.Name.TrimEnd('\\')})"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Bellek tam bu sırada çıkarılmış veya bozuk.
            }
        }
        return drives;
    }
}

public delegate List<BackupDrive> FindBackupDrives();
