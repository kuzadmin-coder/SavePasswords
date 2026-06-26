using Avalonia.Controls;
using Avalonia.Interactivity;

namespace PasswordManager.App.Views;

/// <summary>
/// Модальный диалог обновления учётной записи: ввод нового пароля + подтверждение.
/// Применяется ко всем записям с тем же логином. Возвращает введённый пароль через
/// <c>ShowDialog&lt;string?&gt;</c>, либо <c>null</c>, если пользователь отменил ввод.
/// </summary>
public partial class UpdateCredentialWindow : Window
{
    public UpdateCredentialWindow() : this("")
    {
    }

    public UpdateCredentialWindow(string username)
    {
        InitializeComponent();

        HeaderText.Text = string.IsNullOrWhiteSpace(username)
            ? "Новый пароль будет применён ко всем записям с этим логином."
            : $"Новый пароль будет применён ко всем записям с логином «{username}».";

        OkButton.Click += OnOk;
        CancelButton.Click += OnCancel;
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        var password = NewPasswordBox.Text ?? "";
        var confirm = ConfirmBox.Text ?? "";

        if (password.Length == 0)
        {
            ShowError("Введите новый пароль.");
            return;
        }
        if (password != confirm)
        {
            ShowError("Пароли не совпадают.");
            return;
        }

        Close(password);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }
}
