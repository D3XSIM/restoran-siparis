using RestoranSiparis.Server.Data;

namespace RestoranSiparis.Server.Services;

/// <summary>İlk kurulumda isteğe bağlı eklenen örnek menü.</summary>
public static class SampleMenu
{
    public static List<Category> Create()
    {
        var categories = Categories();
        categories.SelectMany(c => c.Products).Single(p => p.Name == "Adana kebap").OptionGroups =
        [
            new("Porsiyon", false, [new("Tek porsiyon", 0), new("Bir buçuk porsiyon", 210_00)]),
            new("Ekstra", true, [new("Ekstra lavaş", 20_00), new("Közlenmiş sebze", 60_00)])
        ];
        return categories;
    }

    private static List<Category> Categories() =>
    [
        Category(1, "Çorbalar",
            ("Mercimek çorbası", "Limon ve kıtır ekmekle", 120),
            ("Ezogelin çorbası", "", 120)),
        Category(2, "Ana yemekler",
            ("Adana kebap", "Közlenmiş biber, domates ve lavaşla", 420),
            ("Tavuk şiş", "Pilav ve salatayla", 340),
            ("Izgara köfte", "Patates kızartması ve piyazla", 360),
            ("Karışık pide", "Kıyma, kaşar, sucuk", 290)),
        Category(3, "Salatalar",
            ("Çoban salata", "", 130),
            ("Mevsim salata", "", 120)),
        Category(4, "Tatlılar",
            ("Künefe", "Antep fıstığıyla, 15 dakikada hazırlanır", 220),
            ("Fırın sütlaç", "", 140)),
        Drinks()
    ];

    private static Category Category(int order, string name, params (string Name, string Description, int Lira)[] products) => new()
    {
        Name = name,
        SortOrder = order,
        Products = [.. products.Select((p, index) => new Product
        {
            Name = p.Name, Description = p.Description, Price = p.Lira * 100L, SortOrder = order * 100 + index
        })]
    };

    private static Category Drinks()
    {
        var drinks = Category(5, "İçecekler", ("Çay", "", 30), ("Ayran", "", 50), ("Su", "0,5 litre", 20), ("Kola", "330 ml kutu", 80));
        drinks.SendToKitchen = false;
        foreach (var product in drinks.Products.Where(p => p.Name != "Çay"))
        {
            product.TrackStock = true;
            product.Stock = 48;
            product.LowStockThreshold = 10;
        }
        return drinks;
    }
}
