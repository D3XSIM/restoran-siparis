namespace RestoranSiparis.Server.Infrastructure;

public enum LineStyle { Normal, Small, Bold, Large, Title, Rule }

/// <param name="Amount">Satırın sağına yaslanan tutar.</param>
public record ReceiptLine(string Text, string Amount = "", LineStyle Style = LineStyle.Normal, bool IsCentered = false)
{
    public static readonly ReceiptLine Rule = new("", Style: LineStyle.Rule);
}

/// <summary>Yazıcıdan bağımsız fiş. Kâğıt genişliğine göre yerleştirmek yazıcının işidir.</summary>
/// <param name="Name">Windows'un yazdırma kuyruğunda görünen ad.</param>
/// <param name="Logo">En üste basılacak görsel dosyasının içeriği.</param>
public record Receipt(string Name, List<ReceiptLine> Lines, byte[]? Logo = null);

public interface IReceiptPrinter
{
    /// <summary>Bilgisayara kurulu yazıcıların adları.</summary>
    List<string> FindAll();

    /// <summary>Fişi Windows'un yazdırma kuyruğuna verir; verilemezse hata fırlatır.</summary>
    void Print(string printer, Receipt receipt);

    /// <summary>"Kâğıt bitmiş" gibi kısa bir açıklama. Sorun yoksa veya yazıcı durumunu bildirmiyorsa boştur.</summary>
    string? FindProblem(string printer);
}
