using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.Printing;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Desktop;

/// <summary>Fişleri Windows'a kurulu yazıcıdan basar. Termal yazıcılar da kendi sürücüleriyle böyle görünür.</summary>
public class WindowsPrinter : IReceiptPrinter
{
    // Ölçüler inçin yüzde biri. 80 mm kâğıdın basılabilen genişliği 72 mm'dir; A4 kâğıtta da bu kadarı kullanılır.
    private const float MaxWidth = 283;
    /// <summary>Bundan dar kâğıtta (58 mm) yazılar küçülür.</summary>
    private const float NarrowWidth = 230;
    private const float MaxLogoHeight = 80;

    public List<string> FindAll() => [.. PrinterSettings.InstalledPrinters.Cast<string>().Where(name => !AsksForFile(name)).Order()];

    public void Print(string printer, Receipt receipt)
    {
        using var document = CreateDocument(printer, receipt);
        document.Print();
    }

    public static PrintDocument CreateDocument(string printer, Receipt receipt)
    {
        var document = new PrintDocument { DocumentName = receipt.Name, PrintController = new StandardPrintController() };
        document.PrinterSettings.PrinterName = printer;
        var logo = receipt.Logo is null ? null : ReadLogo(receipt.Logo);
        document.Disposed += (_, _) => logo?.Dispose();
        var next = 0;
        document.BeginPrint += (_, _) => next = 0;
        document.PrintPage += (_, page) =>
        {
            var area = page.PageSettings.PrintableArea;
            next = Draw(page.Graphics!, receipt.Lines, logo, next, Math.Min(area.Width, MaxWidth), area.Height);
            page.HasMorePages = next < receipt.Lines.Count;
        };
        return document;
    }

    /// <summary>Sayfaya sığan satırları çizer, sonraki sayfanın ilk satırını döner.</summary>
    private static int Draw(Graphics graphics, List<ReceiptLine> lines, Image? logo, int first, float width, float height)
    {
        using var left = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.None };
        using var center = new StringFormat(left) { Alignment = StringAlignment.Center };
        var y = first == 0 && logo is not null ? DrawLogo(graphics, logo, width) : 0f;
        for (var i = first; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Style == LineStyle.Rule)
            {
                if (y + 10 > height && i > first) return i;
                using var pen = new Pen(Color.Black, 1) { DashPattern = [3, 2] };
                graphics.DrawLine(pen, 0, y + 5, width, y + 5);
                y += 10;
                continue;
            }

            using var font = FontFor(line.Style, width < NarrowWidth ? 0.85f : 1);
            var amountWidth = line.Amount == "" ? 0 : graphics.MeasureString(line.Amount, font, PointF.Empty, left).Width;
            var textWidth = width - (amountWidth == 0 ? 0 : amountWidth + 8);
            var textHeight = Math.Max(graphics.MeasureString(line.Text, font, new SizeF(textWidth, 10_000), left).Height, font.GetHeight(graphics));
            if (y + textHeight > height && i > first) return i;
            graphics.DrawString(line.Text, font, Brushes.Black, new RectangleF(0, y, textWidth, textHeight + 1), line.IsCentered ? center : left);
            if (line.Amount != "") graphics.DrawString(line.Amount, font, Brushes.Black, width - amountWidth, y, left);
            y += textHeight + 2;
        }
        return lines.Count;
    }

    /// <returns>Logonun altındaki ilk boş yer.</returns>
    private static float DrawLogo(Graphics graphics, Image logo, float width)
    {
        var scale = Math.Min(width * 0.7f / logo.Width, MaxLogoHeight / logo.Height);
        var (logoWidth, logoHeight) = (logo.Width * scale, logo.Height * scale);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(logo, (width - logoWidth) / 2, 0, logoWidth, logoHeight);
        return logoHeight + 6;
    }

    /// <summary>Saydam yerleri beyaz yapar ve büyük görselleri küçültür. Logo okunamazsa fiş logosuz basılır.</summary>
    private static Bitmap? ReadLogo(byte[] content)
    {
        try
        {
            // System.Drawing WebP açamaz; Windows'un kendi çözücüsü üç biçimi de açar.
            using var input = new MemoryStream(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapDecoder.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]));
            using var png = new MemoryStream();
            encoder.Save(png);
            using var image = Image.FromStream(png);

            var scale = Math.Min(1, 800f / Math.Max(image.Width, image.Height));
            var result = new Bitmap(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
            using var graphics = Graphics.FromImage(result);
            graphics.Clear(Color.White);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(image, 0, 0, result.Width, result.Height);
            return result;
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or IOException or COMException or OverflowException)
        {
            return null;
        }
    }

    private static Font FontFor(LineStyle style, float scale) => style switch
    {
        LineStyle.Small => new("Segoe UI", 8 * scale),
        LineStyle.Bold => new("Segoe UI", 10 * scale, FontStyle.Bold),
        LineStyle.Large => new("Segoe UI", 13 * scale, FontStyle.Bold),
        LineStyle.Title => new("Segoe UI", 16 * scale, FontStyle.Bold),
        _ => new("Segoe UI", 10 * scale)
    };

    public string? FindProblem(string printer)
    {
        try
        {
            using var server = new LocalPrintServer();
            using var queue = server.GetPrintQueue(printer);
            if (queue.IsOutOfPaper) return "Kâğıt bitmiş";
            if (queue.IsPaperJammed) return "Kâğıt sıkışmış";
            if (queue.IsDoorOpened) return "Yazıcının kapağı açık";
            if (queue.IsPaused) return "Yazıcı Windows'ta duraklatılmış";
            if (queue.IsOffline || queue.IsNotAvailable) return "Yazıcı kapalı veya bağlı değil";
            return queue.IsInError || queue.NeedUserIntervention ? "Yazıcı hata veriyor" : null;
        }
        catch (PrintSystemException)
        {
            return null; // Ağdaki bazı yazıcıların durumu okunamaz.
        }
    }

    /// <summary>PDF ve faks yazıcıları her fişte pencere açar, sipariş alınırken kullanılamaz.</summary>
    private static bool AsksForFile(string printer)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\Print\Printers\{printer}");
        return key?.GetValue("Port") is string port && port.ToUpperInvariant() is "PORTPROMPT:" or "SHRFAX:" or "FILE:" or "NUL:" or "XPSPORT:";
    }
}
