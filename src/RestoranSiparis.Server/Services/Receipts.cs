using System.Globalization;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

/// <summary>Fişlerin içeriği.</summary>
public static class Receipts
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static Receipt ForKitchen(string tableName, List<OrderItem> items, string createdBy, DateTime at) => new($"Mutfak: {tableName}",
    [
        new(tableName, Style: LineStyle.Title),
        new($"{Time(at)}  {createdBy}"),
        ReceiptLine.Rule,
        .. items.SelectMany(i => KitchenLines(i, i.Quantity))
    ]);

    public static Receipt ForCancelled(string tableName, OrderItem item, int quantity, string reason, string cancelledBy, DateTime at) => new($"İptal: {tableName}",
    [
        new("İPTAL", Style: LineStyle.Title),
        new(tableName, Style: LineStyle.Title),
        new($"{Time(at)}  {cancelledBy}"),
        ReceiptLine.Rule,
        .. KitchenLines(item, quantity),
        .. Optional(reason)
    ]);

    /// <summary>Müşteriye gösterilen hesap. Mali belge değildir.</summary>
    public static Receipt ForBill(Order order, Business business, DateTime at, byte[]? logo = null)
    {
        var totals = OrderMath.Calculate(order);
        var items = order.Items.Where(i => i.Status != ItemStatus.Cancelled).OrderBy(i => i.Id)
            .GroupBy(i => (i.ProductId, i.ProductName, i.Options, i.UnitPrice));
        List<ReceiptLine> lines =
        [
            new(business.Name, Style: LineStyle.Title, IsCentered: true),
            .. Centered(business.ReceiptHeader),
            ReceiptLine.Rule,
            new(order.TableName, Style: LineStyle.Bold)
        ];
        lines.AddRange(Optional(order.CustomerPhone));
        lines.AddRange(Optional(order.CustomerAddress));
        lines.Add(new(at.ToString("d MMMM yyyy HH:mm", Turkish), Style: LineStyle.Small));
        lines.Add(ReceiptLine.Rule);
        foreach (var item in items)
        {
            var quantity = item.Sum(i => i.Quantity);
            lines.Add(new($"{quantity} x {item.Key.ProductName}", Amount(item.Key.UnitPrice * quantity)));
            if (item.Key.Options != "") lines.Add(new($"    {item.Key.Options}", Style: LineStyle.Small));
        }
        lines.Add(ReceiptLine.Rule);
        if (totals.Discount > 0 || totals.Paid > 0) lines.Add(new("Ara toplam", Amount(totals.Subtotal)));
        if (totals.Discount > 0) lines.Add(new("İndirim", $"-{Amount(totals.Discount)}"));
        if (totals.Paid > 0) lines.Add(new("Ödenen", $"-{Amount(totals.Paid)}"));
        lines.Add(new(totals.Paid > 0 ? "KALAN" : "TOPLAM", business.Currency + Amount(totals.Remaining), LineStyle.Large));
        lines.Add(ReceiptLine.Rule);
        lines.AddRange(Centered(business.ReceiptFooter));
        lines.Add(new("Bilgi amaçlıdır, mali değeri yoktur.", Style: LineStyle.Small, IsCentered: true));
        return new($"Hesap: {order.TableName}", lines, logo);
    }

    public static Receipt ForTest(Business business, DateTime at, byte[]? logo = null) => new("Deneme fişi",
    [
        new(business.Name, Style: LineStyle.Title, IsCentered: true),
        .. Centered(business.ReceiptHeader),
        new("Deneme fişi", IsCentered: true),
        ReceiptLine.Rule,
        new("2 x Çay, şöbiyet, ığdır köftesi", Amount(12_345_00)),
        new("TOPLAM", business.Currency + Amount(12_345_00), LineStyle.Large),
        ReceiptLine.Rule,
        .. Centered(business.ReceiptFooter),
        new(at.ToString("d MMMM yyyy HH:mm", Turkish), Style: LineStyle.Small, IsCentered: true)
    ], logo);

    private static IEnumerable<ReceiptLine> KitchenLines(OrderItem item, int quantity) =>
    [
        new($"{quantity} x {item.ProductName}", Style: LineStyle.Large),
        .. Optional(item.Options),
        .. item.Note == "" ? [] : (ReceiptLine[])[new($"NOT: {item.Note}", Style: LineStyle.Bold)]
    ];

    private static IEnumerable<ReceiptLine> Optional(string text) => text == "" ? [] : [new ReceiptLine(text)];

    private static IEnumerable<ReceiptLine> Centered(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => new ReceiptLine(line, IsCentered: true));

    private static string Time(DateTime at) => at.ToString("HH:mm", Turkish);

    private static string Amount(long kurus) => (kurus / 100m).ToString(kurus % 100 == 0 ? "N0" : "N2", Turkish);
}
