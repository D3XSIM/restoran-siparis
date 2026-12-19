using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Data;

// Zamanlar UTC Unix milisaniye, tutarlar kuruş olarak tutulur.

public enum ThemeMode { Light, Dark }
public enum CornerStyle { Square, Normal, Round }
public enum DeviceRole { Till, Waiter, Kitchen }
public enum ItemStatus { Waiting, Preparing, Ready, Served, Cancelled }
public enum PaymentMethod { Cash, Card }

/// <summary>İşletme ayarları. Veritabanında her zaman tek satır (Id = 1) bulunur.</summary>
public class Business
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public bool SetupDone { get; set; }
    public string Name { get; set; } = "Restoran Sipariş";
    public string PasswordHash { get; set; } = "";
    public string RecoveryHash { get; set; } = "";
    public ThemeMode Theme { get; set; } = ThemeMode.Light;
    public string AccentColor { get; set; } = DefaultAccent;
    /// <summary>Boşsa temanın kendi zemini kullanılır.</summary>
    public string? BackgroundColor { get; set; }
    public string? BackgroundImage { get; set; }
    /// <summary>Dolu masaların rengi. Boşsa ana renk kullanılır.</summary>
    public string? TableColor { get; set; }
    public CornerStyle Corners { get; set; } = CornerStyle.Normal;
    public string? Logo { get; set; }
    public int FontScale { get; set; } = 100;
    public string Currency { get; set; } = "₺";
    /// <summary>Müşteriler QR kodla menüyü görebilir mi?</summary>
    public bool PublicMenu { get; set; }
    /// <summary>Yedeğin kopyalandığı bellek ("E:\"). Boşsa kopyalama kapalıdır.</summary>
    public string? BackupDrive { get; set; }
    public long? BackupCopiedAt { get; set; }
    /// <summary>Windows'taki yazıcı adları. Boşsa o fiş basılmaz.</summary>
    public string? KitchenPrinter { get; set; }
    public string? BillPrinter { get; set; }
    /// <summary>Hesap fişinde işletme adının altındaki yazı: adres, telefon gibi.</summary>
    public string ReceiptHeader { get; set; } = "";
    /// <summary>Hesap fişinin sonundaki yazı: teşekkür gibi.</summary>
    public string ReceiptFooter { get; set; } = "";
    public bool ReceiptLogo { get; set; } = true;

    public const string DefaultAccent = "#1F6F54";
}

public class Section
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public List<DiningTable> Tables { get; set; } = [];
}

public class DiningTable
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    public Section Section { get; set; } = null!;
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsDeleted { get; set; }
}

/// <summary>Saati geçenler bir gün sonra silinir.</summary>
public class Reservation
{
    public int Id { get; set; }
    public int TableId { get; set; }
    public DiningTable Table { get; set; } = null!;
    public long At { get; set; }
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
}

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    /// <summary>Kapalıysa (ör. şişe içecek) ürünler mutfağa düşmez, doğrudan servise hazır sayılır.</summary>
    public bool SendToKitchen { get; set; } = true;
    public List<Product> Products { get; set; } = [];
}

/// <param name="Price">Ürün fiyatına eklenen fark; "yarım porsiyon" gibi seçeneklerde eksi olabilir.</param>
public record ProductOption(string Name, long Price);

/// <summary>"Porsiyon" veya "Ekstra" gibi bir seçim.</summary>
/// <param name="IsMultiple">Kapalıysa tam olarak biri seçilir, açıksa hiçbiri veya birkaçı seçilebilir.</param>
public record OptionGroup(string Name, bool IsMultiple, List<ProductOption> Options);

public class Product
{
    public int Id { get; set; }
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public long Price { get; set; }
    /// <summary>Değiştirmek için yeni liste atanır.</summary>
    public List<OptionGroup> OptionGroups { get; set; } = [];
    public string? Image { get; set; }
    public int SortOrder { get; set; }
    public bool IsAvailable { get; set; } = true;
    public bool IsDeleted { get; set; }
    public bool TrackStock { get; set; }
    public int Stock { get; set; }
    public int LowStockThreshold { get; set; } = 5;
}

public class Order
{
    public int Id { get; set; }
    /// <summary>Paket ve gel-al siparişinde boştur.</summary>
    public int? TableId { get; set; }
    public DiningTable? Table { get; set; }
    /// <summary>Masa sonradan yeniden adlandırılsa da eski hesapta doğru ad kalsın diye kopyalanır. Pakette "Paket: Ayşe" gibidir.</summary>
    public string TableName { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    /// <summary>Boşsa müşteri siparişi gelip alır.</summary>
    public string CustomerAddress { get; set; } = "";
    public bool IsOpen { get; set; } = true;
    public long OpenedAt { get; set; }
    public long? ClosedAt { get; set; }
    public int DiscountPercent { get; set; }
    public long DiscountAmount { get; set; }
    public List<OrderItem> Items { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public Guid SubmissionId { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string ProductName { get; set; } = "";
    /// <summary>Seçilenlerin adları: "Bir buçuk porsiyon, Ekstra peynir".</summary>
    public string Options { get; set; } = "";
    /// <summary>Seçeneklerin fiyat farkı dahildir.</summary>
    public long UnitPrice { get; set; }
    public int Quantity { get; set; }
    public string Note { get; set; } = "";
    public ItemStatus Status { get; set; }
    public bool ForKitchen { get; set; }
    public bool StockDeducted { get; set; }
    public string CreatedBy { get; set; } = "";
    public long CreatedAt { get; set; }
    public long StatusChangedAt { get; set; }
    public string? CancelReason { get; set; }
    public string? CancelledBy { get; set; }
}

/// <summary>Cihazın ürettiği kimlik. Aynı gönderim iki kez gelirse ikincisi yok sayılır.</summary>
public class Submission
{
    public Guid Id { get; set; }
    public int OrderId { get; set; }
    public long CreatedAt { get; set; }
}

/// <summary>Henüz yazdırılmamış mutfak fişi; yazdırılınca silinir.</summary>
public class PrintJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long CreatedAt { get; set; }
    public Receipt Receipt { get; set; } = null!;
}

public class Payment
{
    /// <summary>Cihazın ürettiği kimlik; tekrar denenen ödemenin çiftlenmesini önler.</summary>
    public Guid Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public PaymentMethod Method { get; set; }
    public long Amount { get; set; }
    public string CreatedBy { get; set; } = "";
    public long CreatedAt { get; set; }
    public long? VoidedAt { get; set; }
}

public class Device
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DeviceRole Role { get; set; }
    public string TokenHash { get; set; } = "";
    /// <summary>Programın kurulu olduğu bilgisayarın kendi penceresi.</summary>
    public bool IsLocal { get; set; }
    public long CreatedAt { get; set; }
    public long LastSeenAt { get; set; }
}
