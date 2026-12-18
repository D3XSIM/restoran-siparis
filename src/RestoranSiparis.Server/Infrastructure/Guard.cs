using System.Text.RegularExpressions;

namespace RestoranSiparis.Server.Infrastructure;

/// <summary>Dışarıdan gelen değerlerin ortak kontrolleri.</summary>
public static partial class Guard
{
    public const long MaxAmount = 100_000_000; // 1 milyon lira

    public static string Text(string? value, string label, int maxLength)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) throw AppException.BadRequest($"{label} boş olamaz.");
        return OptionalText(text, label, maxLength);
    }

    public static string OptionalText(string? value, string label, int maxLength)
    {
        var text = (value ?? "").Trim();
        if (text.Length > maxLength) throw AppException.BadRequest($"{label} en fazla {maxLength} karakter olabilir.");
        return text;
    }

    public static long Amount(long value, string label, long min = 0)
    {
        if (value < min || value > MaxAmount) throw AppException.BadRequest($"{label} geçerli değil.");
        return value;
    }

    public static int Range(int value, string label, int min, int max)
    {
        if (value < min || value > max) throw AppException.BadRequest($"{label} {min} ile {max} arasında olmalı.");
        return value;
    }

    public static string Color(string? value, string label)
    {
        if (value is null || !HexColor().IsMatch(value)) throw AppException.BadRequest($"{label} geçerli bir renk değil.");
        return value.ToUpperInvariant();
    }

    public static Guid ClientId(Guid value)
    {
        if (value == Guid.Empty) throw AppException.BadRequest("İstek kimliği eksik.");
        return value;
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();
}
