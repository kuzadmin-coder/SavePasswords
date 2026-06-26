using Avalonia.Controls;
using Avalonia.Interactivity;

namespace PasswordManager.App.Views;

/// <summary>Результат диалога смены мастер-пароля: новый пароль и подсказка к нему.</summary>
public record ChangePasswordResult(string Password, string Hint);

/// <summary>
/// Модальный диалог смены мастер-пароля: новый пароль + подтверждение + подсказка.
/// Возвращает <see cref="ChangePasswordResult"/> через <c>ShowDialog&lt;ChangePasswordResult?&gt;</c>,
/// либо <c>null</c>, если пользователь отменил ввод.
/// </summary>
public partial class ChangePasswordWindow : Window
{
    /// <summary>Минимальная длина мастер-пароля (как при создании хранилища).</summary>
    private const int MinLength = 4;

    /// <param name="currentHint">Текущая подсказка, которой предзаполняется поле.</param>
    public ChangePasswordWindow(string currentHint = "")
    {
        InitializeComponent();

        HintBox.Text = currentHint;
        OkButton.Click += OnOk;
        CancelButton.Click += OnCancel;
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        var password = NewPasswordBox.Text ?? "";
        var confirm = ConfirmBox.Text ?? "";

        if (password.Length < MinLength)
        {
            ShowError($"Мастер-пароль слишком короткий (минимум {MinLength} символа).");
            return;
        }
        if (password != confirm)
        {
            ShowError("Пароли не совпадают.");
            return;
        }

        Close(new ChangePasswordResult(password, HintBox.Text ?? ""));
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }
}