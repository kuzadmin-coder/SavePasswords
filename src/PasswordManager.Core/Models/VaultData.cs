namespace PasswordManager.Core.Models;

/// <summary>
/// The decrypted contents of a vault. Serialized to JSON, then encrypted.
/// </summary>
public class VaultData
{
    public List<PasswordEntry> Entries { get; set; } = new();
}
