using System;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using PasswordManager.App.ViewModels;

namespace PasswordManager.App;

/// <summary>
/// Maps a ViewModel instance to its matching View by naming convention,
/// e.g. ViewModels.VaultViewModel -> Views.VaultView.
/// </summary>
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? data)
    {
        if (data is null)
            return null;

        var name = data.GetType().FullName!
            .Replace("ViewModels", "Views", StringComparison.Ordinal)
            .Replace("ViewModel", "View", StringComparison.Ordinal);

        var type = Type.GetType(name);
        if (type != null)
            return (Control)Activator.CreateInstance(type)!;

        return new TextBlock { Text = "View not found: " + name };
    }

    public bool Match(object? data) => data is ViewModelBase;
}
