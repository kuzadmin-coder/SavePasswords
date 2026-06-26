namespace PasswordManager.Core.Models;

/// <summary>
/// Suggested environment names. Environments are free-form strings, so users can add
/// their own; these are just the defaults offered as autocomplete suggestions.
/// </summary>
public static class Environments
{
    public const string Default = "Default";

    public static readonly string[] Suggested = { "Default", "Dev", "Stage", "Prod" };
}
