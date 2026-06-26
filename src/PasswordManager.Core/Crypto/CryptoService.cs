using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace PasswordManager.Core.Crypto;

/// <summary>
/// Low-level cryptographic primitives:
///   - Key derivation: Argon2id with memory-hard default parameters.
///   - Encryption: AES-256 in GCM mode (authenticated encryption).
/// AES-GCM provides confidentiality AND integrity, so a wrong master
/// password or a tampered file is detected as an authentication failure.
/// </summary>
public static class CryptoService
{
    public const string KdfName = "ARGON2ID";
    public const string LegacyPbkdf2KdfName = "PBKDF2-SHA256";

    /// <summary>Default Argon2id time cost.</summary>
    public const int DefaultIterations = 3;

    /// <summary>Default Argon2id memory cost in KiB (64 MiB).</summary>
    public const int DefaultMemorySizeKb = 64 * 1024;

    /// <summary>Default Argon2id parallelism.</summary>
    public const int DefaultParallelism = 4;

    public const int KeySize = 32;   // 256-bit AES key
    public const int SaltSize = 16;  // 128-bit salt
    public const int NonceSize = 12; // AES-GCM standard nonce size
    public const int TagSize = 16;   // 128-bit authentication tag

    /// <summary>Derives a 256-bit key from a master password and salt using Argon2id.</summary>
    public static byte[] DeriveKey(
        string password,
        byte[] salt,
        int iterations,
        int memorySizeKb = DefaultMemorySizeKb,
        int parallelism = DefaultParallelism)
    {
        ValidateArgon2Parameters(salt, iterations, memorySizeKb, parallelism);

        var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            Iterations = iterations,
            MemorySize = memorySizeKb,
            DegreeOfParallelism = parallelism
        };

        return argon2.GetBytes(KeySize);
    }

    /// <summary>Derives a key from vault metadata, including legacy PBKDF2 files.</summary>
    public static byte[] DeriveKey(
        string password,
        byte[] salt,
        string kdf,
        int iterations,
        int memorySizeKb,
        int parallelism)
    {
        return kdf switch
        {
            KdfName => DeriveKey(password, salt, iterations, memorySizeKb, parallelism),
            LegacyPbkdf2KdfName => DerivePbkdf2Key(password, salt, iterations),
            _ => throw new NotSupportedException($"Unsupported key derivation function: {kdf}")
        };
    }

    private static byte[] DerivePbkdf2Key(string password, byte[] salt, int iterations)
    {
        using var pbkdf2 = new Rfc2898DeriveBytes(
            password, salt, iterations, HashAlgorithmName.SHA256);
        return pbkdf2.GetBytes(KeySize);
    }

    private static void ValidateArgon2Parameters(byte[] salt, int iterations, int memorySizeKb, int parallelism)
    {
        if (salt.Length == 0)
            throw new ArgumentException("Salt must not be empty.", nameof(salt));
        if (iterations <= 0)
            throw new ArgumentOutOfRangeException(nameof(iterations), "Iterations must be positive.");
        if (memorySizeKb <= 0)
            throw new ArgumentOutOfRangeException(nameof(memorySizeKb), "Memory size must be positive.");
        if (parallelism <= 0)
            throw new ArgumentOutOfRangeException(nameof(parallelism), "Parallelism must be positive.");
    }

    /// <summary>Cryptographically secure random bytes.</summary>
    public static byte[] GenerateRandomBytes(int size)
    {
        var bytes = new byte[size];
        RandomNumberGenerator.Fill(bytes);
        return bytes;
    }

    /// <summary>Encrypts plaintext with AES-256-GCM under the given key.</summary>
    public static (byte[] nonce, byte[] cipherText, byte[] tag) Encrypt(byte[] plaintext, byte[] key)
    {
        var nonce = GenerateRandomBytes(NonceSize);
        var cipherText = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, cipherText, tag);
        return (nonce, cipherText, tag);
    }

    /// <summary>
    /// Decrypts AES-256-GCM ciphertext. Throws <see cref="CryptographicException"/>
    /// if the key is wrong or the data has been tampered with.
    /// </summary>
    public static byte[] Decrypt(byte[] nonce, byte[] cipherText, byte[] tag, byte[] key)
    {
        var plaintext = new byte[cipherText.Length];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(nonce, cipherText, tag, plaintext);
        return plaintext;
    }
}
