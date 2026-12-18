using Microsoft.Data.Sqlite;

namespace RestoranSiparis.Server.Infrastructure;

/// <summary>İşletme verisinin diskteki yerleri.</summary>
public class DataPaths
{
    public DataPaths(string root)
    {
        Root = Path.GetFullPath(root);
        Database = Path.Combine(Root, "restoran.db");
        Uploads = Path.Combine(Root, "gorseller");
        Backups = Path.Combine(Root, "yedekler");
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Uploads);
        Directory.CreateDirectory(Backups);
    }

    public string Root { get; }
    public string Database { get; }
    public string Uploads { get; }
    public string Backups { get; }

    public string ConnectionString => ConnectionStringFor(Database);

    public static string ConnectionStringFor(string file, bool pooling = true) =>
        new SqliteConnectionStringBuilder { DataSource = file, ForeignKeys = true, Pooling = pooling }.ToString();
}
