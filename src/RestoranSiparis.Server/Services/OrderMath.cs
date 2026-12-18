using RestoranSiparis.Server.Data;

namespace RestoranSiparis.Server.Services;

public readonly record struct OrderTotals(long Subtotal, long Discount, long Total, long Paid)
{
    public long Remaining => Total - Paid;
}

public static class OrderMath
{
    public static OrderTotals Calculate(Order order)
    {
        var subtotal = order.Items.Where(i => i.Status != ItemStatus.Cancelled).Sum(i => i.UnitPrice * i.Quantity);
        // Yüzde indirimi sonradan eklenen ürünlere de uygulanır; yarım kuruş yukarı yuvarlanır.
        var discount = order.DiscountPercent > 0
            ? (subtotal * order.DiscountPercent + 50) / 100
            : Math.Min(order.DiscountAmount, subtotal);
        var paid = order.Payments.Where(p => p.VoidedAt is null).Sum(p => p.Amount);
        return new OrderTotals(subtotal, discount, subtotal - discount, paid);
    }
}
