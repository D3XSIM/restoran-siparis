using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

public record NameRequest(string? Name);
public record AddTablesRequest(int SectionId, int Count);
public record TableRequest(int SectionId, string? Name);

/// <summary>Bölüm ve masa tanımları.</summary>
public class FloorService(AppDb db, LiveNotifier live, TimeProvider time)
{
    private const int MaxTables = 500;

    public Task SaveSectionAsync(int? id, NameRequest request)
    {
        var name = Guard.Text(request.Name, "Bölüm adı", 40);
        return ChangeAsync(async () =>
        {
            if (id is null)
            {
                var order = (await db.Sections.MaxAsync(s => (int?)s.SortOrder) ?? 0) + 1;
                db.Sections.Add(new Section { Name = name, SortOrder = order });
            }
            else (await FindSectionAsync(id.Value)).Name = name;
        });
    }

    public Task DeleteSectionAsync(int id) => ChangeAsync(async () =>
    {
        var section = await FindSectionAsync(id);
        var tables = await db.Tables.Where(t => t.SectionId == id).ToListAsync();
        if (tables.Any(t => !t.IsDeleted)) throw AppException.Conflict("Önce bölümdeki masaları silin veya taşıyın.");
        if (tables.Count > 0)
        {
            // Silinen masalar eski hesaplarda geçtiği için kayıtları korunur, başka bölüme bağlanır.
            var other = await db.Sections.FirstOrDefaultAsync(s => s.Id != id)
                ?? throw AppException.Conflict("Son bölüm silinemez. Adını değiştirebilirsiniz.");
            tables.ForEach(t => t.SectionId = other.Id);
            await db.SaveChangesAsync();
        }
        db.Sections.Remove(section);
    });

    public Task AddTablesAsync(AddTablesRequest request)
    {
        Guard.Range(request.Count, "Masa sayısı", 1, 100);
        return ChangeAsync(async () =>
        {
            await FindSectionAsync(request.SectionId);
            await AddNumberedTablesAsync(request.SectionId, request.Count);
        });
    }

    internal async Task AddNumberedTablesAsync(int sectionId, int count)
    {
        var names = (await db.Tables.Where(t => !t.IsDeleted).Select(t => t.Name).ToListAsync()).ToHashSet();
        if (names.Count + count > MaxTables) throw AppException.BadRequest($"En fazla {MaxTables} masa tanımlanabilir.");
        var sort = await db.Tables.MaxAsync(t => (int?)t.SortOrder) ?? 0;
        for (var number = 1; count > 0; number++)
        {
            var name = $"Masa {number}";
            if (!names.Add(name)) continue;
            db.Tables.Add(new DiningTable { SectionId = sectionId, Name = name, SortOrder = ++sort });
            count--;
        }
    }

    public Task UpdateTableAsync(int id, TableRequest request)
    {
        var name = Guard.Text(request.Name, "Masa adı", 30);
        return ChangeAsync(async () =>
        {
            var table = await FindTableAsync(id);
            await FindSectionAsync(request.SectionId);
            if (await db.Tables.AnyAsync(t => t.Id != id && !t.IsDeleted && t.Name == name))
                throw AppException.Conflict("Bu adda başka bir masa var.");
            table.Name = name;
            table.SectionId = request.SectionId;
            var open = await db.Orders.FirstOrDefaultAsync(o => o.TableId == id && o.IsOpen);
            if (open is not null) open.TableName = name;
        });
    }

    public Task DeleteTableAsync(int id) => ChangeAsync(async () =>
    {
        var table = await FindTableAsync(id);
        if (await db.Orders.AnyAsync(o => o.TableId == id && o.IsOpen))
            throw AppException.Conflict("Açık hesabı olan masa silinemez.");
        var now = time.GetUtcNow().ToUnixTimeMilliseconds();
        if (await db.Reservations.AnyAsync(r => r.TableId == id && r.At > now))
            throw AppException.Conflict("Bu masaya rezervasyon yazılmış. Önce rezervasyonu silin veya başka masaya alın.");
        table.IsDeleted = true;
    });

    private async Task ChangeAsync(Func<Task> change)
    {
        await db.InTransactionAsync(async () =>
        {
            await change();
            await db.SaveChangesAsync();
        });
        await live.ChangedAsync(Topics.Tables, Topics.Kitchen);
    }

    private async Task<Section> FindSectionAsync(int id) =>
        await db.Sections.FindAsync(id) ?? throw AppException.NotFound("Bölüm bulunamadı.");

    private async Task<DiningTable> FindTableAsync(int id) =>
        await db.Tables.FirstOrDefaultAsync(t => t.Id == id && !t.IsDeleted) ?? throw AppException.NotFound("Masa bulunamadı.");
}
