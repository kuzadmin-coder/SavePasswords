namespace PasswordManager.Core.Models;

/// <summary>
/// A single stored credential:
///   Resource name → environment (dev/stage/prod) → URL or machine → login + password.
/// Lives in plaintext in memory only; it is encrypted as part of the whole vault
/// when written to disk.
/// </summary>
public class PasswordEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Logical resource this credential belongs to (the tree group).</summary>
    public string ResourceName { get; set; } = "";

    /// <summary>
    /// Deployment environment — a free-form, extensible label (e.g. Default, Dev,
    /// Stage, Prod, or any custom value the user types).
    /// </summary>
    public string Environment { get; set; } = "Default";

    /// <summary>Whether <see cref="Address"/> is a URL (browser) or a machine (RDP).</summary>
    public ConnectionType ConnectionType { get; set; } = ConnectionType.Url;

    /// <summary>A URL when <see cref="ConnectionType"/> is Url, or a host name / IP when Machine.</summary>
    public string Address { get; set; } = "";

    /// <summary>RDP port, used only for machine connections.</summary>
    public int RdpPort { get; set; } = 3389;

    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Notes { get; set; } = "";

    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ModifiedUtc { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Friendly name for the tree group header.</summary>
    public string DisplayResource =>
        string.IsNullOrWhiteSpace(ResourceName) ? "(без названия)" : ResourceName;

    /// <summary>Short caption used in lists/trees, e.g. "Prod · host01".</summary>
    public string DisplayLeaf =>
        $"{(string.IsNullOrWhiteSpace(Environment) ? "—" : Environment)} · {(string.IsNullOrWhiteSpace(Address) ? "—" : Address)}";

    /// <summary>Caption without the address, used in the tree, e.g. "Prod".</summary>
    public string DisplayEnvironment =>
        string.IsNullOrWhiteSpace(Environment) ? "—" : Environment;
}
