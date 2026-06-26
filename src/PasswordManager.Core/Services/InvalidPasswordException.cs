namespace PasswordManager.Core.Services;

/// <summary>Thrown when a vault cannot be decrypted with the supplied master password.</summary>
public class InvalidPasswordException : Exception
{
    public InvalidPasswordException()
        : base("Invalid master password, or the vault file is corrupted.") { }
}
