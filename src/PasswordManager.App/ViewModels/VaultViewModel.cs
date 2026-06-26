using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PasswordManager.App.Services;
using PasswordManager.App.Views;
using PasswordManager.Core.Models;
using PasswordManager.Core.Services;
using PasswordManager.Core.Util;

namespace PasswordManager.App.ViewModels;

/// <summary>
/// Экран хранилища. Показывает учётные данные списком или деревом (ресурс → окружение),
/// с формой редактирования и кнопкой подключения, которая открывает браузер (URL) или
/// запускает RDP (имя машины).
/// </summary>
public partial class VaultViewModel : ViewModelBase
{
    private readonly VaultService _vault;
    private readonly Action _onLock;

    private Guid? _editingId;

    /// <summary>Плоский список (левая панель, режим списка).</summary>
    public ObservableCollection<PasswordEntry> Entries { get; } = new();

    /// <summary>Группы дерева (левая панель, режим дерева).</summary>
    public ObservableCollection<ResourceGroup> ResourceGroups { get; } = new();

    /// <summary>Подсказки окружений (расширяемый список).</summary>
    public ObservableCollection<string> KnownEnvironments { get; } = new();

    public IReadOnlyList<BrowserInfo> InstalledBrowsers { get; }

    [ObservableProperty] private bool _isTreeView = true;
    [ObservableProperty] private int _loginDelaySeconds = 5;

    /// <summary>
    /// Если включено, при автозаполнении после ввода логина выжидается ещё один
    /// таймаут перед вводом пароля (для двухшаговых форм входа).
    /// </summary>
    [ObservableProperty] private bool _delayBeforePassword;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _showPassword;

    [ObservableProperty] private PasswordEntry? _selectedEntry;
    [ObservableProperty] private object? _selectedTreeItem;
    [ObservableProperty] private BrowserInfo _selectedBrowser;

    // Поля формы редактирования.
    [ObservableProperty] private string _editResourceName = "";
    [ObservableProperty] private string _editEnvironment = Environments.Default;
    [ObservableProperty] private ConnectionType _editConnectionType = ConnectionType.Url;
    [ObservableProperty] private string _editAddress = "";
    [ObservableProperty] private int _editRdpPort = 3389;
    [ObservableProperty] private string _editUsername = "";
    [ObservableProperty] private string _editPassword = "";
    [ObservableProperty] private string _editNotes = "";

    public VaultViewModel(VaultService vault, Action onLock)
    {
        _vault = vault;
        _onLock = onLock;
        InstalledBrowsers = ConnectionLauncher.GetInstalledBrowsers();
        _selectedBrowser = InstalledBrowsers[0];
        RefreshList();
    }

    public string VaultPath => _vault.FilePath;

    // Подписи / видимость в зависимости от типа подключения.
    public bool IsUrl => EditConnectionType == ConnectionType.Url;
    public bool IsMachine => EditConnectionType == ConnectionType.Machine;
    public string AddressLabel => IsUrl ? "URL-адрес" : "Имя машины / IP";
    public string ConnectActionLabel => IsUrl ? "Открыть в браузере" : "Подключиться по RDP";

    /// <summary>Индекс типа подключения для ComboBox (0 = URL, 1 = машина/RDP).</summary>
    public int ConnectionTypeIndex
    {
        get => EditConnectionType == ConnectionType.Url ? 0 : 1;
        set
        {
            var type = value == 1 ? ConnectionType.Machine : ConnectionType.Url;
            if (type != EditConnectionType)
                EditConnectionType = type;
        }
    }

    partial void OnSearchTextChanged(string value) => RefreshList();

    partial void OnEditConnectionTypeChanged(ConnectionType value)
    {
        OnPropertyChanged(nameof(IsUrl));
        OnPropertyChanged(nameof(IsMachine));
        OnPropertyChanged(nameof(ConnectionTypeIndex));
        OnPropertyChanged(nameof(AddressLabel));
        OnPropertyChanged(nameof(ConnectActionLabel));
    }

    partial void OnSelectedEntryChanged(PasswordEntry? value)
    {
        if (value != null) LoadEntry(value);
    }

    partial void OnSelectedTreeItemChanged(object? value)
    {
        if (value is PasswordEntry entry) LoadEntry(entry);
    }

    private void LoadEntry(PasswordEntry value)
    {
        _editingId = value.Id;
        EditResourceName = value.ResourceName;
        EditEnvironment = value.Environment;
        EditConnectionType = value.ConnectionType;
        EditAddress = value.Address;
        EditRdpPort = value.RdpPort;
        EditUsername = value.Username;
        EditPassword = value.Password;
        EditNotes = value.Notes;
        ShowPassword = false;
        Status = "";
    }

    private void RefreshList()
    {
        var query = _vault.Data.Entries.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var s = SearchText.Trim();
            query = query.Where(e =>
                e.ResourceName.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                e.Username.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                e.Address.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                e.Environment.Contains(s, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = query
            .OrderBy(e => e.ResourceName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Environment, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Entries.Clear();
        foreach (var e in ordered)
            Entries.Add(e);

        ResourceGroups.Clear();
        foreach (var grp in ordered.GroupBy(e => e.DisplayResource, StringComparer.OrdinalIgnoreCase))
        {
            var node = new ResourceGroup(grp.Key);
            foreach (var e in grp)
                node.Items.Add(e);
            ResourceGroups.Add(node);
        }

        UpdateKnownEnvironments();
    }

    private void UpdateKnownEnvironments()
    {
        var envs = new List<string>(Environments.Suggested);
        foreach (var e in _vault.Data.Entries)
        {
            if (!string.IsNullOrWhiteSpace(e.Environment)
                && !envs.Contains(e.Environment, StringComparer.OrdinalIgnoreCase))
            {
                envs.Add(e.Environment);
            }
        }

        KnownEnvironments.Clear();
        foreach (var s in envs)
            KnownEnvironments.Add(s);
    }

    private void Reselect(Guid id)
    {
        var entry = _vault.Data.Entries.FirstOrDefault(e => e.Id == id);
        SelectedEntry = entry;
        SelectedTreeItem = entry;
    }

    [RelayCommand]
    private void NewEntry()
    {
        SelectedEntry = null;
        SelectedTreeItem = null;
        _editingId = null;
        EditResourceName = "";
        EditEnvironment = Environments.Default;
        EditConnectionType = ConnectionType.Url;
        EditAddress = "";
        EditRdpPort = 3389;
        EditUsername = "";
        EditPassword = "";
        EditNotes = "";
        ShowPassword = false;
        Status = "Новая запись — заполните форму и нажмите «Сохранить».";
    }

    [RelayCommand]
    private void SaveEntry()
    {
        if (string.IsNullOrWhiteSpace(EditResourceName))
        {
            Status = "Укажите название ресурса.";
            return;
        }

        if (_editingId is Guid id)
        {
            var entry = _vault.Data.Entries.FirstOrDefault(e => e.Id == id);
            if (entry != null)
            {
                Apply(entry);
                entry.ModifiedUtc = DateTimeOffset.UtcNow;
            }
        }
        else
        {
            var entry = new PasswordEntry();
            Apply(entry);
            _vault.Data.Entries.Add(entry);
            _editingId = entry.Id;
        }

        _vault.Save();
        RefreshList();
        Reselect(_editingId!.Value);
        Status = "Сохранено.";
    }

    /// <summary>
    /// Создаёт копию текущей записи: сохраняет содержимое формы как новую отдельную
    /// запись (с новым Id) и переключает редактирование на неё.
    /// </summary>
    [RelayCommand]
    private void DuplicateEntry()
    {
        if (string.IsNullOrWhiteSpace(EditResourceName))
        {
            Status = "Укажите название ресурса.";
            return;
        }

        var copy = new PasswordEntry();
        Apply(copy);
        _vault.Data.Entries.Add(copy);
        _editingId = copy.Id;

        _vault.Save();
        RefreshList();
        Reselect(copy.Id);
        Status = "Создана копия записи.";
    }

    private void Apply(PasswordEntry entry)
    {
        entry.ResourceName = EditResourceName.Trim();
        entry.Environment = string.IsNullOrWhiteSpace(EditEnvironment)
            ? Environments.Default
            : EditEnvironment.Trim();
        entry.ConnectionType = EditConnectionType;
        entry.Address = EditAddress.Trim();
        entry.RdpPort = EditRdpPort;
        entry.Username = EditUsername;
        entry.Password = EditPassword;
        entry.Notes = EditNotes;
    }

    [RelayCommand]
    private void DeleteEntry()
    {
        if (_editingId is not Guid id) return;

        var entry = _vault.Data.Entries.FirstOrDefault(e => e.Id == id);
        if (entry != null) _vault.Data.Entries.Remove(entry);

        _vault.Save();
        NewEntry();
        RefreshList();
        Status = "Запись удалена.";
    }

    [RelayCommand]
    private void GeneratePassword()
    {
        EditPassword = PasswordGenerator.Generate(new PasswordGeneratorOptions { Length = 20 });
        ShowPassword = true;
        Status = "Сгенерирован новый пароль из 20 символов.";
    }

    [RelayCommand]
    private async Task Connect()
    {
        if (string.IsNullOrWhiteSpace(EditAddress))
        {
            Status = "Адрес не указан.";
            return;
        }

        string message;
        try
        {
            if (EditConnectionType == ConnectionType.Url)
            {
                ConnectionLauncher.OpenUrl(EditAddress, SelectedBrowser);
                message = $"Открываю {EditAddress} …";
            }
            else
            {
                ConnectionLauncher.LaunchRdp(EditAddress, EditRdpPort, EditUsername, EditPassword);
                message = $"Запускаю RDP к {EditAddress} …";
            }
        }
        catch (Exception ex)
        {
            Status = "Не удалось запустить: " + ex.Message;
            return;
        }

        // Показываем сообщение ненадолго, затем очищаем строку состояния.
        Status = message;
        await Task.Delay(3000);
        if (Status == message)
            Status = "";
    }

    [RelayCommand]
    private async Task BrowserLogin()
    {
        if (string.IsNullOrWhiteSpace(EditAddress))
        {
            Status = "Адрес не указан.";
            return;
        }

        try
        {
            ConnectionLauncher.OpenUrl(EditAddress, SelectedBrowser);
        }
        catch (Exception ex)
        {
            Status = "Не удалось открыть браузер: " + ex.Message;
            return;
        }

        var user = EditUsername;
        var pass = EditPassword;

        var delayMs = Math.Max(0, LoginDelaySeconds) * 1000;
        var beforePassMs = DelayBeforePassword ? delayMs : 0;
        Status = $"Открываю страницу, через {Math.Max(0, LoginDelaySeconds)} с заполню поля…";
        await Task.Delay(delayMs); // ждём загрузку страницы входа
        await Task.Run(() => InputAutomation.FillLogin(user, pass, beforePassMs));

        var message = "Данные введены в активное окно браузера.";
        Status = message;
        await Task.Delay(3000);
        if (Status == message)
            Status = "";
    }

    [RelayCommand]
    private async Task Authorize()
    {
        var user = EditUsername;
        var pass = EditPassword;
        if (string.IsNullOrEmpty(user) && string.IsNullOrEmpty(pass))
        {
            Status = "Нет логина и пароля для ввода.";
            return;
        }

        var delaySec = Math.Max(0, LoginDelaySeconds);
        var beforePassMs = DelayBeforePassword ? delaySec * 1000 : 0;
        Status = $"Через {delaySec} с введу данные в активное окно… Переключитесь на нужное окно.";
        await Task.Delay(delaySec * 1000);
        await Task.Run(() => InputAutomation.FillLogin(user, pass, beforePassMs));

        var message = "Данные введены в активное окно.";
        Status = message;
        await Task.Delay(3000);
        if (Status == message)
            Status = "";
    }

    [RelayCommand]
    private async Task TypeAddress()
    {
        var address = EditAddress;
        if (string.IsNullOrWhiteSpace(address))
        {
            Status = "Адрес не указан.";
            return;
        }

        var delaySec = Math.Max(0, LoginDelaySeconds);
        Status = $"Через {delaySec} с введу адрес в активное окно… Переключитесь на нужное окно.";
        await Task.Delay(delaySec * 1000);
        await Task.Run(() => InputAutomation.FillText(address));

        var message = "Адрес введён в активное окно.";
        Status = message;
        await Task.Delay(3000);
        if (Status == message)
            Status = "";
    }

    [RelayCommand]
    private async Task CopyPassword()
    {
        await CopyToClipboardAsync(EditPassword);
        Status = "Пароль скопирован в буфер обмена.";
    }

    [RelayCommand]
    private async Task CopyUsername()
    {
        await CopyToClipboardAsync(EditUsername);
        Status = "Логин скопирован в буфер обмена.";
    }

    /// <summary>
    /// Обновляет учётную запись: открывает модальный диалог для ввода нового пароля
    /// и применяет его ко всем записям хранилища, у которых логин совпадает с текущим.
    /// </summary>
    [RelayCommand]
    private async Task UpdateCredential()
    {
        var login = EditUsername;
        if (string.IsNullOrWhiteSpace(login))
        {
            Status = "Укажите логин — пароль обновляется у всех записей с этим логином.";
            return;
        }

        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop
            || desktop.MainWindow is not { } owner)
            return;

        var newPassword = await new UpdateCredentialWindow(login).ShowDialog<string?>(owner);
        if (string.IsNullOrEmpty(newPassword))
            return; // пользователь отменил

        var matches = _vault.Data.Entries
            .Where(e => string.Equals(e.Username, login, StringComparison.Ordinal))
            .ToList();

        var now = DateTimeOffset.UtcNow;
        foreach (var entry in matches)
        {
            entry.Password = newPassword;
            entry.ModifiedUtc = now;
        }

        EditPassword = newPassword;

        _vault.Save();
        RefreshList();
        if (_editingId is Guid id) Reselect(id);

        Status = $"Пароль обновлён у записей с логином «{login}»: {matches.Count}.";
    }

    // ===== Экспорт / импорт =====

    /// <summary>Экспорт всех записей в CSV (открытый текст, для таблиц и других программ).</summary>
    [RelayCommand]
    private async Task ExportAllCsv()
    {
        var provider = GetStorageProvider();
        if (provider is null) return;

        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт всех записей в CSV",
            SuggestedFileName = "passwords.csv",
            DefaultExtension = "csv",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("CSV (*.csv)") { Patterns = new[] { "*.csv" } }
            }
        });
        if (file is null) return;

        try
        {
            var csv = ExchangeService.ExportCsv(_vault.Data.Entries);
            // UTF-8 с BOM — чтобы кириллица корректно открывалась в Excel.
            await WriteTextAsync(file, csv, new UTF8Encoding(true));
        }
        catch (Exception ex)
        {
            Status = "Не удалось экспортировать: " + ex.Message;
            return;
        }

        Status = $"Экспортировано записей: {_vault.Data.Entries.Count} → {file.Name}";
    }

    /// <summary>Экспорт выбранной записи в переносимый файл обмена (.pmx).</summary>
    [RelayCommand]
    private async Task ExportEntry()
    {
        var entry = CurrentEntry();
        if (entry is null)
        {
            Status = "Выберите запись для экспорта.";
            return;
        }

        var provider = GetStorageProvider();
        if (provider is null) return;

        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт записи",
            SuggestedFileName = MakeSafeFileName(entry.DisplayResource) + "." + ExchangeService.FileExtension,
            DefaultExtension = ExchangeService.FileExtension,
            FileTypeChoices = new[] { ExchangeFileType }
        });
        if (file is null) return;

        try
        {
            var text = ExchangeService.Export(new[] { entry });
            await WriteTextAsync(file, text, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Status = "Не удалось экспортировать: " + ex.Message;
            return;
        }

        Status = $"Запись экспортирована → {file.Name}";
    }

    /// <summary>
    /// Экспорт выбранной записи в буфер обмена в виде текста файла обмена (зашифрован
    /// внутренним ключом). Текст можно вставить в сообщение/файл и импортировать в другой
    /// копии программы.
    /// </summary>
    [RelayCommand]
    private async Task ExportEntryClipboard()
    {
        var entry = CurrentEntry();
        if (entry is null)
        {
            Status = "Выберите запись для экспорта.";
            return;
        }

        try
        {
            var text = ExchangeService.Export(new[] { entry });
            await CopyToClipboardAsync(text);
        }
        catch (Exception ex)
        {
            Status = "Не удалось скопировать: " + ex.Message;
            return;
        }

        Status = $"Запись «{entry.DisplayResource}» скопирована в буфер обмена.";
    }

    /// <summary>Экспорт всей группы (всех записей одного ресурса) в файл обмена (.pmx).</summary>
    [RelayCommand]
    private async Task ExportGroup()
    {
        var group = CurrentGroupName();
        if (group is null)
        {
            Status = "Выберите группу (ресурс) для экспорта.";
            return;
        }

        var items = _vault.Data.Entries
            .Where(e => string.Equals(e.DisplayResource, group, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (items.Count == 0)
        {
            Status = "В выбранной группе нет записей.";
            return;
        }

        var provider = GetStorageProvider();
        if (provider is null) return;

        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт группы",
            SuggestedFileName = MakeSafeFileName(group) + "." + ExchangeService.FileExtension,
            DefaultExtension = ExchangeService.FileExtension,
            FileTypeChoices = new[] { ExchangeFileType }
        });
        if (file is null) return;

        try
        {
            var text = ExchangeService.Export(items);
            await WriteTextAsync(file, text, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Status = "Не удалось экспортировать: " + ex.Message;
            return;
        }

        Status = $"Экспортирована группа «{group}»: записей {items.Count} → {file.Name}";
    }

    /// <summary>Импорт записей из файла обмена (.pmx), созданного любой копией программы.</summary>
    [RelayCommand]
    private async Task Import()
    {
        var provider = GetStorageProvider();
        if (provider is null) return;

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Импорт файла обмена",
            AllowMultiple = false,
            FileTypeFilter = new[] { ExchangeFileType }
        });
        if (files.Count == 0) return;

        List<PasswordEntry> imported;
        try
        {
            string text;
            await using (var stream = await files[0].OpenReadAsync())
            using (var reader = new StreamReader(stream))
                text = await reader.ReadToEndAsync();

            imported = ExchangeService.Import(text);
        }
        catch (Exception ex)
        {
            Status = "Не удалось импортировать: " + ex.Message;
            return;
        }

        AddImported(imported);
    }

    /// <summary>
    /// Импорт записей из буфера обмена — текста файла обмена, ранее скопированного
    /// командой «Экспорт записи (в буфер обмена)».
    /// </summary>
    [RelayCommand]
    private async Task ImportClipboard()
    {
        var text = await GetClipboardTextAsync();
        if (string.IsNullOrWhiteSpace(text))
        {
            Status = "Буфер обмена пуст.";
            return;
        }

        List<PasswordEntry> imported;
        try
        {
            imported = ExchangeService.Import(text);
        }
        catch (Exception ex)
        {
            Status = "В буфере обмена нет корректного файла обмена: " + ex.Message;
            return;
        }

        AddImported(imported);
    }

    /// <summary>Добавляет импортированные записи в хранилище, сохраняет и обновляет список.</summary>
    private void AddImported(List<PasswordEntry> imported)
    {
        foreach (var e in imported)
        {
            // Новый Id, чтобы не было коллизий с уже имеющимися записями.
            e.Id = Guid.NewGuid();
            _vault.Data.Entries.Add(e);
        }

        _vault.Save();
        RefreshList();
        Status = $"Импортировано записей: {imported.Count}";
    }

    /// <summary>Запись, которую сейчас имеет смысл экспортировать: редактируемая или выбранная.</summary>
    private PasswordEntry? CurrentEntry()
    {
        if (_editingId is Guid id)
        {
            var editing = _vault.Data.Entries.FirstOrDefault(e => e.Id == id);
            if (editing != null) return editing;
        }
        return SelectedEntry ?? SelectedTreeItem as PasswordEntry;
    }

    /// <summary>Имя группы (ресурса) для экспорта: из выбранного узла дерева или текущей записи.</summary>
    private string? CurrentGroupName()
    {
        if (SelectedTreeItem is ResourceGroup g) return g.Name;
        return CurrentEntry()?.DisplayResource;
    }

    private static readonly FilePickerFileType ExchangeFileType =
        new("Файл обмена менеджера паролей (*." + ExchangeService.FileExtension + ")")
        {
            Patterns = new[] { "*." + ExchangeService.FileExtension }
        };

    private static IStorageProvider? GetStorageProvider()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            && desktop.MainWindow is { } window)
            return window.StorageProvider;
        return null;
    }

    private static async Task WriteTextAsync(IStorageFile file, string text, Encoding encoding)
    {
        await using var stream = await file.OpenWriteAsync();
        if (stream.CanSeek)
            stream.SetLength(0); // перезапись: убираем «хвост» прежнего, более длинного файла
        await using var writer = new StreamWriter(stream, encoding);
        await writer.WriteAsync(text);
    }

    private static string MakeSafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(clean) ? "export" : clean;
    }

    [RelayCommand]
    private void Lock() => _onLock();

    /// <summary>
    /// Смена мастер-пароля (того, что вводится при входе). Открывает модальный диалог
    /// для ввода нового пароля и сразу перешифровывает хранилище новым ключом.
    /// </summary>
    [RelayCommand]
    private async Task ChangePassword()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop
            || desktop.MainWindow is not { } owner)
            return;

        var result = await new ChangePasswordWindow(_vault.Hint).ShowDialog<ChangePasswordResult?>(owner);
        if (result is null || string.IsNullOrEmpty(result.Password))
            return; // пользователь отменил

        try
        {
            _vault.ChangeMasterPassword(result.Password, result.Hint);
        }
        catch (Exception ex)
        {
            Status = "Не удалось сменить пароль: " + ex.Message;
            return;
        }

        Status = "Мастер-пароль изменён. При следующем входе используйте новый пароль.";
    }

    private static async Task CopyToClipboardAsync(string text)
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            && desktop.MainWindow?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text ?? "");
        }
    }

    private static async Task<string?> GetClipboardTextAsync()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            && desktop.MainWindow?.Clipboard is { } clipboard)
        {
            return await clipboard.TryGetTextAsync();
        }
        return null;
    }
}
