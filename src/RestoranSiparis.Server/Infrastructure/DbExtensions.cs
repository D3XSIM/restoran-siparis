using RestoranSiparis.Server.Data;

namespace RestoranSiparis.Server.Infrastructure;

public static class DbExtensions
{
    /// <summary>
    /// SQLite işlemi yazma kilidiyle başlar (BEGIN IMMEDIATE). Bu yüzden içeride yapılan
    /// "oku, kontrol et, yaz" adımlarının arasına başka bir cihaz giremez.
    /// </summary>
    public static async Task<T> InTransactionAsync<T>(this AppDb db, Func<Task<T>> work)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var result = await work();
        await transaction.CommitAsync();
        return result;
    }

    public static Task InTransactionAsync(this AppDb db, Func<Task> work) =>
        db.InTransactionAsync(async () => { await work(); return true; });
}
