using System.Security.Cryptography;
using System.Text;

namespace PasswordManager.Core.Util;

public class PasswordGeneratorOptions
{
    public int Length { get; set; } = 20;
    public bool Lowercase { get; set; } = true;
    public bool Uppercase { get; set; } = true;
    public bool Digits { get; set; } = true;
    public bool Symbols { get; set; } = true;
}

/// <summary>
/// Generates random passwords using a cryptographically secure RNG.
/// Ambiguous characters (0/O, 1/l/I) are excluded for readability.
/// </summary>
public static class PasswordGenerator
{
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digit = "23456789";
    private const string Symbol = "!@#$%^&*()-_=+[]{}";

    public static string Generate(PasswordGeneratorOptions options)
    {
        var pool = new StringBuilder();
        if (options.Lowercase) pool.Append(Lower);
        if (options.Uppercase) pool.Append(Upper);
        if (options.Digits) pool.Append(Digit);
        if (options.Symbols) pool.Append(Symbol);
        if (pool.Length == 0) pool.Append(Lower);

        var chars = pool.ToString();
        var length = Math.Max(4, options.Length);
        var result = new char[length];
        for (var i = 0; i < length; i++)
            result[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)];

        return new string(result);
    }
}
