using System;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using PasswordManager.Core.Services;

namespace PasswordManager.App.ViewModels;

/// <summary>
/// Root view model. Owns the single <see cref="VaultService"/> and swaps the
/// visible page between the unlock screen and the vault screen.
/// </summary>
public partial class MainWindowViewModel : ViewModelBase
{
    private readonly VaultService _vault;

    [ObservableProperty]
    private ViewModelBase _currentPage;

    public MainWindowViewModel()
    {
        // Portable: the vault lives right next to the executable.
        var path = Path.Combine(AppContext.BaseDirectory, "vault.pmv");
        _vault = new VaultService(path);
        _currentPage = new UnlockViewModel(_vault, OnUnlocked);
    }

    private void OnUnlocked()
    {
        CurrentPage = new VaultViewModel(_vault, OnLock);
    }

    private void OnLock()
    {
        _vault.Lock();
        CurrentPage = new UnlockViewModel(_vault, OnUnlocked);
    }
}
