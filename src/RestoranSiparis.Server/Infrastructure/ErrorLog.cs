namespace RestoranSiparis.Server.Infrastructure;

/// <summary>Beklenmeyen hataları veri klasöründeki hata.log dosyasına yazar.</summary>
public class ErrorLog(DataPaths paths)
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private readonly Lock _lock = new();

    public void Write(string context, Exception exception)
    {
        lock (_lock)
        {
            try
            {
                var file = new FileInfo(Path.Combine(paths.Root, "hata.log"));
                if (file.Exists && file.Length > MaxBytes) file.MoveTo(file.FullName + ".eski", overwrite: true);
                File.AppendAllText(Path.Combine(paths.Root, "hata.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Günlük yazılamıyorsa asıl işi bozmayalım.
            }
        }
    }
}
