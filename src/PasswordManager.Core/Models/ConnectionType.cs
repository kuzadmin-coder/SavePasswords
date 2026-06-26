namespace PasswordManager.Core.Models;

/// <summary>
/// How the entry's target should be reached when the user presses "Connect".
/// </summary>
public enum ConnectionType
{
    /// <summary>Address is a web URL — opens a browser.</summary>
    Url,

    /// <summary>Address is a host name / IP — launches an RDP session.</summary>
    Machine
}
