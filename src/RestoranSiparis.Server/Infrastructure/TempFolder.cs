namespace RestoranSiparis.Server.Infrastructure;

/// <summary>İşi bitince kendini silen geçici klasör.</summary>
public sealed class TempFolder : IDisposable
{
    private const string Prefix = "gecici-";

    public TempFolder(string root)
    {
        Path = System.IO.Path.Combine(root, Prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose() => TryDelete(Path);

    /// <summary>Program yarıda kapandığında kalan geçici klasörleri temizler.</summary>
    public static void DeleteLeftovers(string root)
    {
        foreach (var folder in Directory.EnumerateDirectories(root, Prefix + "*")) TryDelete(folder);
    }

    private static void TryDelete(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Dosya hâlâ kullanılıyor olabilir; bir sonraki açılışta silinir.
        }
    }
}
