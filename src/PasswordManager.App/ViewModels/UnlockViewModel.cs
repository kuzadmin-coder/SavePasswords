using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PasswordManager.Core.Services;

namespace PasswordManager.App.ViewModels;

/// <summary>
/// Create-or-unlock screen. If no vault file exists yet, asks the user to set
/// (and confirm) a master password; otherwise asks for the existing one.
/// </summary>
public partial class UnlockViewModel : ViewModelBase
{
    /// <summary>
    /// Подсказка по умолчанию, показываемая при наведении, если пользователь не
    /// задал собственную.
    /// </summary>
    public const string DefaultHint =
        "Мастер-пароль защищает всё хранилище и нигде не сохраняется. " +
        "Если его потерять, восстановить данные будет невозможно. " +
        "Используйте длинную надёжную фразу.";

    private readonly VaultService _vault;
    private readonly Action _onUnlocked;

    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string _confirmPassword = "";
    [ObservableProperty] private string _hint = "";
    [ObservableProperty] private string _error = "";

    public UnlockViewModel(VaultService vault, Action onUnlocked)
    {
        _vault = vault;
        _onUnlocked = onUnlocked;
        IsNewVault = !_vault.VaultExists;
    }

    /// <summary>True when there is no vault yet, so we are creating one.</summary>
    public bool IsNewVault { get; }

    public string VaultPath => _vault.FilePath;

    public string ActionLabel => IsNewVault ? "Создать хранилище" : "Открыть";

    /// <summary>
    /// Текст всплывающей подсказки на поле мастер-пароля: пользовательская
    /// подсказка из файла хранилища, либо <see cref="DefaultHint"/>, если не задана.
    /// </summary>
    public string EffectiveHint
    {
        get
        {
            var stored = _vault.ReadHint();
            return string.IsNullOrWhiteSpace(stored) ? DefaultHint : stored;
        }
    }

    [RelayCommand]
    private void Submit()
    {
        Error = "";
        try
        {
            if (IsNewVault)
            {
                if (Password.Length < 4)
                {
                    Error = "Мастер-пароль слишком короткий (минимум 4 символа).";
                    return;
                }
                if (Password != ConfirmPassword)
                {
                    Error = "Пароли не совпадают.";
                    return;
                }
                _vault.Create(Password, Hint);
            }
            else
            {
                _vault.Open(Password);
            }

            _onUnlocked();
        }
        catch (InvalidPasswordException)
        {
            Error = "Неверный мастер-пароль.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }
}
