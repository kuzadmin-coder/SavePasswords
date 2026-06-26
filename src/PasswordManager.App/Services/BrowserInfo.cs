namespace PasswordManager.App.Services;

/// <summary>An installed browser the user can choose to open URLs with.</summary>
public class BrowserInfo
{
    public string Name { get; set; } = "";

    /// <summary>Full path to the browser executable. Empty = system default browser.</summary>
    public string ExecutablePath { get; set; } = "";

    public override string ToString() => Name;
}
