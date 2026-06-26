using System.Collections.ObjectModel;
using PasswordManager.Core.Models;

namespace PasswordManager.App.ViewModels;

/// <summary>A tree node grouping all credentials that share a resource name.</summary>
public class ResourceGroup
{
    public ResourceGroup(string name) => Name = name;

    public string Name { get; }

    public ObservableCollection<PasswordEntry> Items { get; } = new();
}
