using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using PasswordManager.Core.Crypto;
using PasswordManager.Core.Models;

namespace PasswordManager.Core.Services;

/// <summary>
/// Manages a single encrypted vault file on disk. The master password is held
/// in memory only while the vault is unlocked; the plaintext is never written
/// to disk. Every <see cref="Save"/> re-derives the key with a fresh random
/// salt and nonce.
/// </summary>
public class VaultService
{
    private static readonly JsonSerializerOptions PayloadJson = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions FileJson = new()
    {
        WriteIndented = true
    };

    private string? _password;
    private string _hint = "";
    private int _iterations = CryptoService.DefaultIterations;
    private int _memorySizeKb = CryptoService.DefaultMemorySizeKb;
    private int _parallelism = CryptoService.DefaultParallelism;

    public VaultService(string filePath)
    {
        FilePath = filePath;
    }

    /// <summary>Full path to the encrypted vault file (.pmv).</summary>
    public string FilePath { get; }

    /// <summary>Decrypted vault contents. Empty until the vault is opened/created.</summary>
    public VaultData Data { get; private set; } = new();

    /// <summary>True while the vault is unlocked.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>True if a vault file already exists at <see cref="FilePath"/>.</summary>
    public bool VaultExists => File.Exists(FilePath);

    /// <summary>
    /// User-defined master-password hint for the current vault. Empty when the
    /// user has not set one. Persisted unencrypted on <see cref="Save"/>.
    /// </summary>
    public string Hint => _hint;

    /// <summary>Creates a brand new, empty vault and writes it to disk.</summary>
    public void Create(string masterPassword, string hint = "")
    {
        if (string.IsNullOrEmpty(masterPassword))
            throw new ArgumentException("Master password must not be empty.", nameof(masterPassword));

        Data = new VaultData();
        _password = masterPassword;
        _hint = hint ?? "";
        _iterations = CryptoService.DefaultIterations;
        _memorySizeKb = CryptoService.DefaultMemorySizeKb;
        _parallelism = CryptoService.DefaultParallelism;
        IsOpen = true;
        Save();
    }

    /// <summary>
    /// Reads the unencrypted master-password hint stored in the vault file
    /// without needing the master password. Returns an empty string if no vault
    /// exists, the file is unreadable, or no hint was set.
    /// </summary>
    public string ReadHint()
    {
        if (!VaultExists)
            return "";
        try
        {
            var json = File.ReadAllText(FilePath);
            var file = JsonSerializer.Deserialize<EncryptedVaultFile>(json);
            return file?.Hint ?? "";
        }
        catch
        {
            return "";
        }
    }

    /// <summary>Opens and decrypts an existing vault with the given master password.</summary>
    public void Open(string masterPassword)
    {
        var json = File.ReadAllText(FilePath);
        var file = JsonSerializer.Deserialize<EncryptedVaultFile>(json)
                   ?? throw new InvalidDataException("Vault file is empty or corrupted.");

        var salt = Convert.FromBase64String(file.Salt);
        var nonce = Convert.FromBase64String(file.Nonce);
        var cipherText = Convert.FromBase64String(file.CipherText);
        var tag = Convert.FromBase64String(file.Tag);

        var key = CryptoService.DeriveKey(
            masterPassword,
            salt,
            file.Kdf,
            file.Iterations,
            file.MemorySizeKb,
            file.Parallelism);

        byte[] plaintext;
        try
        {
            plaintext = CryptoService.Decrypt(nonce, cipherText, tag, key);
        }
        catch (CryptographicException)
        {
            // Authentication failed: wrong password or tampered file.
            throw new InvalidPasswordException();
        }

        Data = JsonSerializer.Deserialize<VaultData>(plaintext, PayloadJson) ?? new VaultData();
        _password = masterPassword;
        _hint = file.Hint ?? "";
        _iterations = CryptoService.DefaultIterations;
        _memorySizeKb = CryptoService.DefaultMemorySizeKb;
        _parallelism = CryptoService.DefaultParallelism;
        IsOpen = true;
    }

    /// <summary>Encrypts the current data and writes it to disk atomically.</summary>
    public void Save()
    {
        if (_password is null)
            throw new InvalidOperationException("Vault is not open.");

        var salt = CryptoService.GenerateRandomBytes(CryptoService.SaltSize);
        var key = CryptoService.DeriveKey(_password, salt, _iterations, _memorySizeKb, _parallelism);

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(Data, PayloadJson);
        var (nonce, cipherText, tag) = CryptoService.Encrypt(plaintext, key);

        var file = new EncryptedVaultFile
        {
            Kdf = CryptoService.KdfName,
            Iterations = _iterations,
            MemorySizeKb = _memorySizeKb,
            Parallelism = _parallelism,
            Salt = Convert.ToBase64String(salt),
            Nonce = Convert.ToBase64String(nonce),
            CipherText = Convert.ToBase64String(cipherText),
            Tag = Convert.ToBase64String(tag),
            Hint = _hint,
        };

        var json = JsonSerializer.Serialize(file, FileJson);

        // Write to a temp file first, then swap, so a crash mid-write can't
        // destroy an existing vault.
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, json);
        if (File.Exists(FilePath))
            File.Replace(tmp, FilePath, null);
        else
            File.Move(tmp, FilePath);
    }

    /// <summary>Changes the master password and immediately re-encrypts the vault.</summary>
    public void ChangeMasterPassword(string newPassword, string hint = "")
    {
        if (!IsOpen)
            throw new InvalidOperationException("Vault is not open.");
        if (string.IsNullOrEmpty(newPassword))
            throw new ArgumentException("Password must not be empty.", nameof(newPassword));

        _password = newPassword;
        _hint = hint ?? "";
        Save();
    }

    /// <summary>Clears all secrets from memory and locks the vault.</summary>
    public void Lock()
    {
        _password = null;
        _hint = "";
        Data = new VaultData();
        IsOpen = false;
    }
}
