using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

/// <summary>Raporu saklanabilecek veya muhasebeciye verilebilecek bir Excel dosyasına çevirir.</summary>
public static class ReportExcel
{
    public static byte[] Create(ReportDto report, Business business, TimeZoneInfo zone)
    {
        List<object[]> summary =
        [
            [new Heading(business.Name)],
            ["İlk gün", report.From],
            ["Son gün", report.To],
            [],
            [new Heading("Özet"), new Heading($"Tutar ({business.Currency})")],
            ["Ciro", new Money(report.Cash + report.Card)],
            ["Nakit", new Money(report.Cash)],
            ["Kart", new Money(report.Card)],
            ["Yapılan indirim", new Money(report.Discount)],
            ["Geri alınan ödeme", new Money(report.Voided)],
            ["Kapanan hesap sayısı", report.OrderCount]
        ];
        List<Sheet> sheets = [new("Özet", [28, 18], summary)];

        if (report.Period != ReportPeriod.Day)
            sheets.Add(Table("Günler", [14, 16, 16, 16, 16], ["Tarih", "Ciro", "Nakit", "Kart", "Kapanan hesap"],
                report.Days.Select(d => new object[] { d.Date, new Money(d.Cash + d.Card), new Money(d.Cash), new Money(d.Card), d.OrderCount })));
        sheets.Add(Table("Ürünler", [36, 10, 16], ["Ürün", "Adet", "Tutar"], report.Products.Select(Sales)));
        sheets.Add(Table("Garsonlar", [36, 10, 16], ["Garson", "Adet", "Tutar"], report.Waiters.Select(Sales)));
        sheets.Add(Table("İptaller", [18, 24, 36, 10, 16, 36, 24], ["Zaman", "Masa", "Ürün", "Adet", "Tutar", "Neden", "İptal eden"],
            report.Cancelled.Select(c => new object[]
            {
                TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(c.CancelledAt), zone).DateTime,
                c.TableName, c.ProductName, c.Quantity, new Money(c.Amount), c.Reason, c.CancelledBy
            })));
        return Xlsx.Create(sheets);
    }

    private static object[] Sales(SalesDto sales) => [sales.Name, sales.Quantity, new Money(sales.Amount)];

    private static Sheet Table(string name, double[] widths, string[] headings, IEnumerable<object[]> rows) =>
        new(name, widths, [[.. headings.Select(h => new Heading(h))], .. rows]);
}
