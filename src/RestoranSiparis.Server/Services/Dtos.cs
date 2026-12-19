using RestoranSiparis.Server.Data;

namespace RestoranSiparis.Server.Services;

public record AppearanceDto(
    bool SetupDone, string Name, ThemeMode Theme, string AccentColor, string? BackgroundColor,
    string? BackgroundImage, string? Logo, int FontScale, string Currency, string? TableColor, CornerStyle Corners)
{
    public static AppearanceDto From(Business b) =>
        new(b.SetupDone, b.Name, b.Theme, b.AccentColor, b.BackgroundColor, b.BackgroundImage, b.Logo, b.FontScale, b.Currency, b.TableColor, b.Corners);
}

public record ProductDto(
    int Id, int CategoryId, string Name, string Description, long Price, string? Image, int SortOrder,
    bool IsAvailable, bool TrackStock, int Stock, int LowStockThreshold, List<OptionGroup> OptionGroups);

public record CategoryDto(int Id, string Name, int SortOrder, bool SendToKitchen, List<ProductDto> Products);

public record TableDto(int Id, string Name, int SortOrder, TableOrderDto? Order);
public record TableOrderDto(int Id, long OpenedAt, long Total, long Remaining, int ItemCount, int ReadyCount);
public record TakeawayDto(int Id, string Name, TableOrderDto Order);
public record CustomerDto(string? Name, string? Phone, string? Address);
public record SectionDto(int Id, string Name, int SortOrder, List<TableDto> Tables);

public record OrderItemDto(
    int Id, int ProductId, string ProductName, string Options, long UnitPrice, int Quantity, string Note, ItemStatus Status,
    bool ForKitchen, string CreatedBy, long CreatedAt, string? CancelReason, string? CancelledBy);

public record PaymentDto(Guid Id, PaymentMethod Method, long Amount, long CreatedAt);

public record OrderDto(
    int Id, int? TableId, string TableName, CustomerDto? Customer, bool IsOpen, long OpenedAt, int DiscountPercent, long DiscountAmount,
    long Subtotal, long Discount, long Total, long Paid, long Remaining,
    List<OrderItemDto> Items, List<PaymentDto> Payments)
{
    public static OrderDto From(Order o)
    {
        var totals = OrderMath.Calculate(o);
        return new(o.Id, o.TableId, o.TableName,
            o.TableId is null ? new CustomerDto(o.CustomerName, o.CustomerPhone, o.CustomerAddress) : null, o.IsOpen, o.OpenedAt, o.DiscountPercent, o.DiscountAmount,
            totals.Subtotal, totals.Discount, totals.Total, totals.Paid, totals.Remaining,
            [.. o.Items.OrderBy(i => i.Id).Select(i => new OrderItemDto(i.Id, i.ProductId, i.ProductName, i.Options, i.UnitPrice,
                i.Quantity, i.Note, i.Status, i.ForKitchen, i.CreatedBy, i.CreatedAt, i.CancelReason, i.CancelledBy))],
            [.. o.Payments.Where(p => p.VoidedAt is null).OrderBy(p => p.CreatedAt)
                .Select(p => new PaymentDto(p.Id, p.Method, p.Amount, p.CreatedAt))]);
    }
}

public record KitchenItemDto(int Id, string ProductName, string Options, int Quantity, string Note, ItemStatus Status, long StatusChangedAt);
public record KitchenTicketDto(Guid Id, string TableName, string CreatedBy, long CreatedAt, List<KitchenItemDto> Items);

public record DeviceDto(int Id, string Name, DeviceRole Role, bool IsLocal, long CreatedAt, long LastSeenAt);
public record BackupDto(string Name, long Size, long CreatedAt);
