namespace PasswordManager.Core.Crypto;

/// <summary>
/// On-disk representation of an encrypted vault. All binary fields are Base64.
/// This is the only thing ever written to the .pmv file.
/// </summary>
public class EncryptedVaultFile
{
    /// <summary>File format version, for forward compatibility.</summary>
    public int Version { get; set; } = 2;

    /// <summary>Key derivation function identifier.</summary>
    public string Kdf { get; set; } = CryptoService.KdfName;

    /// <summary>Cipher identifier.</summary>
    public string Cipher { get; set; } = "AES-256-GCM";

    /// <summary>Argon2id time cost actually used for this file.</summary>
    public int Iterations { get; set; } = CryptoService.DefaultIterations;

    /// <summary>Argon2id memory cost in KiB actually used for this file.</summary>
    public int MemorySizeKb { get; set; } = CryptoService.DefaultMemorySizeKb;

    /// <summary>Argon2id parallelism actually used for this file.</summary>
    public int Parallelism { get; set; } = CryptoService.DefaultParallelism;

    /// <summary>Random salt for key derivation (Base64).</summary>
    public string Salt { get; set; } = "";

    /// <summary>Random AES-GCM nonce (Base64).</summary>
    public string Nonce { get; set; } = "";

    /// <summary>Encrypted payload (Base64).</summary>
    public string CipherText { get; set; } = "";

    /// <summary>AES-GCM authentication tag (Base64).</summary>
    public string Tag { get; set; } = "";

    /// <summary>
    /// Optional, user-defined master-password hint. Stored unencrypted so it can
    /// be shown on the unlock screen before the vault is decrypted. Empty means
    /// the UI falls back to its default hint text.
    /// </summary>
    public string Hint { get; set; } = "";
}
