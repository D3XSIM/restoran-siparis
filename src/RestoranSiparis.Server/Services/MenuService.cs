using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

public record CategoryRequest(string? Name, bool SendToKitchen);
public record ProductRequest(
    int CategoryId, string? Name, string? Description, long Price, string? Image,
    bool IsAvailable, bool TrackStock, int InitialStock, int LowStockThreshold, List<OptionGroup>? OptionGroups = null);
/// <summary>Change: rafa eklenen/çıkan miktar. SetTo: sayım sonucu. Yalnızca biri doldurulur.</summary>
public record StockRequest(int? Change, int? SetTo);
public record ReorderRequest(List<int>? Ids);

public record PublicMenuDto(bool IsOn);

/// <summary>Müşterinin gördüğü menü: stok adedi gibi işletmeye özel bilgiler yoktur.</summary>
public record PublicProductDto(string Name, string Description, long Price, string? Image, bool IsSoldOut, List<OptionGroup> OptionGroups);
public record PublicCategoryDto(string Name, List<PublicProductDto> Products);

public class MenuService(AppDb db, LiveNotifier live, MediaService media)
{
    public const int MaxStock = 1_000_000;

    public async Task<List<CategoryDto>> GetAsync()
    {
        var categories = await db.Categories.AsNoTracking()
            .Include(c => c.Products.Where(p => !p.IsDeleted))
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync();
        return [.. categories.Select(c => new CategoryDto(c.Id, c.Name, c.SortOrder, c.SendToKitchen,
            [.. c.Products.OrderBy(p => p.SortOrder).ThenBy(p => p.Id).Select(p => new ProductDto(p.Id, p.CategoryId, p.Name,
                p.Description, p.Price, p.Image, p.SortOrder, p.IsAvailable, p.TrackStock, p.Stock, p.LowStockThreshold,
                p.OptionGroups))]))];
    }

    public async Task<List<PublicCategoryDto>> GetPublicAsync()
    {
        if (!(await db.GetBusinessAsync()).PublicMenu) throw AppException.NotFound("Menü şu anda telefondan görüntülenemiyor.");
        return [.. (await GetAsync())
            .Select(c => new PublicCategoryDto(c.Name, [.. c.Products.Where(p => p.IsAvailable)
                .Select(p => new PublicProductDto(p.Name, p.Description, p.Price, p.Image, p.TrackStock && p.Stock == 0, p.OptionGroups))]))
            .Where(c => c.Products.Count > 0)];
    }

    public async Task<PublicMenuDto> GetPublicStateAsync() => new((await db.GetBusinessAsync()).PublicMenu);

    public async Task SetPublicStateAsync(PublicMenuDto request)
    {
        (await db.GetBusinessAsync()).PublicMenu = request.IsOn;
        await db.SaveChangesAsync();
    }

    public Task SaveCategoryAsync(int? id, CategoryRequest request)
    {
        var name = Guard.Text(request.Name, "Kategori adı", 60);
        return ChangeAsync(async () =>
        {
            Category category;
            if (id is null)
            {
                category = new Category { SortOrder = (await db.Categories.MaxAsync(c => (int?)c.SortOrder) ?? 0) + 1 };
                db.Categories.Add(category);
            }
            else category = await db.Categories.FindAsync(id) ?? throw AppException.NotFound("Kategori bulunamadı.");
            category.Name = name;
            category.SendToKitchen = request.SendToKitchen;
        });
    }

    public Task DeleteCategoryAsync(int id) => ChangeAsync(async () =>
    {
        var category = await db.Categories.Include(c => c.Products).FirstOrDefaultAsync(c => c.Id == id)
            ?? throw AppException.NotFound("Kategori bulunamadı.");
        if (category.Products.Any(p => !p.IsDeleted))
            throw AppException.Conflict("Önce kategorideki ürünleri silin veya taşıyın.");
        if (category.Products.Count > 0)
        {
            // Silinen ürünler eski hesaplarda geçtiği için kayıtları korunur, başka kategoriye bağlanır.
            var other = await db.Categories.FirstOrDefaultAsync(c => c.Id != id)
                ?? throw AppException.Conflict("Geçmiş siparişlerde kullanılan son kategori silinemez. Adını değiştirebilirsiniz.");
            foreach (var product in category.Products.ToList()) product.CategoryId = other.Id;
            await db.SaveChangesAsync();
        }
        db.Categories.Remove(category);
    });

    public Task ReorderCategoriesAsync(ReorderRequest request) => ChangeAsync(async () =>
    {
        var ids = request.Ids ?? [];
        foreach (var category in await db.Categories.ToListAsync())
        {
            var index = ids.IndexOf(category.Id);
            if (index >= 0) category.SortOrder = index;
        }
    });

    public Task SaveProductAsync(int? id, ProductRequest request)
    {
        var name = Guard.Text(request.Name, "Ürün adı", 80);
        var description = Guard.OptionalText(request.Description, "Açıklama", 300);
        Guard.Amount(request.Price, "Fiyat");
        var optionGroups = CheckOptions(request.OptionGroups ?? [], request.Price);
        Guard.Range(request.LowStockThreshold, "Stok uyarı sınırı", 0, MaxStock);
        media.EnsureExists(request.Image);

        return ChangeAsync(async () =>
        {
            if (!await db.Categories.AnyAsync(c => c.Id == request.CategoryId)) throw AppException.BadRequest("Kategori seçin.");
            Product product;
            if (id is null)
            {
                product = new Product
                {
                    Stock = Guard.Range(request.InitialStock, "Stok", 0, MaxStock),
                    SortOrder = (await db.Products.MaxAsync(p => (int?)p.SortOrder) ?? 0) + 1
                };
                db.Products.Add(product);
            }
            else
            {
                // Stok burada değişmez: form açıkken yapılan satışlar ezilirdi. Onun için ayrı işlem var.
                product = await FindAsync(id.Value);
            }
            product.CategoryId = request.CategoryId;
            product.Name = name;
            product.Description = description;
            product.Price = request.Price;
            product.OptionGroups = optionGroups;
            product.Image = request.Image;
            product.IsAvailable = request.IsAvailable;
            product.TrackStock = request.TrackStock;
            product.LowStockThreshold = request.LowStockThreshold;
        });
    }

    private static List<OptionGroup> CheckOptions(List<OptionGroup> groups, long productPrice)
    {
        if (groups.Count > 10) throw AppException.BadRequest("Bir üründe en fazla 10 seçenek grubu olabilir.");
        var result = groups.Select(group =>
        {
            var name = Guard.Text(group.Name, "Seçenek grubunun adı", 40);
            var options = (group.Options ?? []).Select(option =>
            {
                Guard.Amount(Math.Abs(option.Price), $"{name} fiyat farkı");
                return new ProductOption(Guard.Text(option.Name, $"{name} seçeneğinin adı", 40), option.Price);
            }).ToList();
            if (options.Count is 0 or > 20) throw AppException.BadRequest($"{name} için 1 ile 20 arası seçenek ekleyin.");
            // Siparişteki seçim adla eşleştirilir.
            EnsureDistinct(options.Select(o => o.Name));
            return new OptionGroup(name, group.IsMultiple, options);
        }).ToList();
        EnsureDistinct(result.Select(g => g.Name));

        var cheapest = productPrice + result.Sum(g => g.IsMultiple
            ? g.Options.Where(o => o.Price < 0).Sum(o => o.Price)
            : g.Options.Min(o => o.Price));
        if (cheapest < 0) throw AppException.BadRequest("Seçeneklerle ürün fiyatı sıfırın altına düşüyor.");
        return result;
    }

    private static void EnsureDistinct(IEnumerable<string> names)
    {
        var seen = new HashSet<string>();
        foreach (var name in names)
            if (!seen.Add(name)) throw AppException.BadRequest($"\"{name}\" seçeneklerde iki kez geçiyor.");
    }

    public Task DeleteProductAsync(int id) => ChangeAsync(async () =>
    {
        var product = await FindAsync(id);
        product.IsDeleted = true;
        product.Image = null;
    });

    public Task ChangeStockAsync(int id, StockRequest request)
    {
        if (request.Change is null == request.SetTo is null) throw AppException.BadRequest("Stok miktarı girin.");
        return ChangeAsync(async () =>
        {
            var product = await FindAsync(id);
            var next = request.SetTo ?? product.Stock + (long)request.Change!.Value;
            if (next is < 0 or > MaxStock) throw AppException.BadRequest($"Stok 0 ile {MaxStock} arasında olmalı.");
            product.Stock = (int)next;
        });
    }

    private async Task ChangeAsync(Func<Task> change)
    {
        await db.InTransactionAsync(async () =>
        {
            await change();
            await db.SaveChangesAsync();
        });
        await live.ChangedAsync(Topics.Menu);
    }

    private async Task<Product> FindAsync(int id) =>
        await db.Products.FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted) ?? throw AppException.NotFound("Ürün bulunamadı.");
}
