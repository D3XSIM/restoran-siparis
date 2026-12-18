using System.Security.Cryptography;
using System.Text;

namespace RestoranSiparis.Server.Security;

public static class Secrets
{
    private const int Iterations = 210_000;
    // Birbirine karışan karakterler (0/O, 1/I/L) yok.
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static string NewRecoveryCode()
    {
        var raw = RandomNumberGenerator.GetString(CodeAlphabet, 16);
        return string.Join('-', raw.Chunk(4).Select(part => new string(part)));
    }

    public static string NormalizeRecoveryCode(string? code) =>
        new((code ?? "").ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());

    public static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(Derive(password, salt, Iterations))}";
    }

    public static bool VerifyPassword(string password, string stored)
    {
        var parts = stored.Split('.');
        if (parts.Length != 3) return false;
        var actual = Derive(password, Convert.FromBase64String(parts[1]), int.Parse(parts[0]));
        return CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(parts[2]));
    }

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA512, 32);
}
