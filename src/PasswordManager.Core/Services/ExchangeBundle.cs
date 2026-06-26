namespace PasswordManager.Core.Services;

/// <summary>
/// Конверт файла обмена (.pmx): записи, зашифрованные встроенным «внутренним
/// ключом обмена». Все двоичные поля — Base64. Это единственное, что
/// записывается в файл обмена.
/// </summary>
public class ExchangeBundle
{
    /// <summary>
    /// Метка формата — отличает файл обмена от прочих JSON-файлов. По умолчанию пуста,
    /// чтобы JSON без этого поля не принимался за валидный файл обмена; при экспорте
    /// устанавливается в <see cref="ExchangeService.FormatMagic"/>.
    /// </summary>
    public string Magic { get; set; } = "";

    /// <summary>Версия формата файла обмена.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Случайный AES-GCM nonce (Base64).</summary>
    public string Nonce { get; set; } = "";

    /// <summary>Зашифрованные записи (Base64).</summary>
    public string CipherText { get; set; } = "";

    /// <summary>Тег аутентификации AES-GCM (Base64).</summary>
    public string Tag { get; set; } = "";
}