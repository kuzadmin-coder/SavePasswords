using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PasswordManager.Core.Crypto;
using PasswordManager.Core.Models;

namespace PasswordManager.Core.Services;

/// <summary>
/// Перенос записей между разными копиями программы — у разных пользователей,
/// на разных компьютерах, с разными мастер-паролями.
///
/// Файлы обмена (.pmx) шифруются НЕ мастер-паролем пользователя, а встроенным
/// «внутренним ключом обмена». Этот ключ одинаков во всех копиях программы,
/// поэтому любой пользователь может импортировать экспортированный другим
/// пользователем файл, не зная его мастер-пароля. Ключ задаётся детерминированно
/// (SHA-256 от константы, зашитой в программу), а данные шифруются AES-256-GCM —
/// это скрывает содержимое от случайного просмотра и гарантирует целостность
/// (повреждённый или подменённый файл не пройдёт проверку при импорте).
///
/// CSV-экспорт, напротив, формирует ОТКРЫТЫЙ текст (для переноса в другие
/// программы и таблицы) и ключом не защищён.
/// </summary>
public static class ExchangeService
{
    /// <summary>
    /// Кодовая фраза встроенного ключа обмена. Одинакова во всех копиях программы —
    /// именно она делает файлы обмена переносимыми между пользователями.
    /// </summary>
    private const string ExchangeKeyPhrase = "PasswordManager.Exchange.v1::shared-portable-key";

    /// <summary>Метка формата файла обмена.</summary>
    public const string FormatMagic = "PMX1";

    /// <summary>Расширение файла обмена (без точки).</summary>
    public const string FileExtension = "pmx";

    private static readonly JsonSerializerOptions PayloadJson = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions FileJson = new()
    {
        WriteIndented = true
    };

    /// <summary>Детерминированный 256-битный ключ обмена, общий для всех копий программы.</summary>
    private static byte[] ExchangeKey => SHA256.HashData(Encoding.UTF8.GetBytes(ExchangeKeyPhrase));

    /// <summary>
    /// Шифрует записи внутренним ключом обмена и возвращает текст файла обмена (.pmx).
    /// </summary>
    public static string Export(IEnumerable<PasswordEntry> entries)
    {
        var list = entries.ToList();
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(list, PayloadJson);
        var (nonce, cipherText, tag) = CryptoService.Encrypt(plaintext, ExchangeKey);

        var bundle = new ExchangeBundle
        {
            Magic = FormatMagic,
            Nonce = Convert.ToBase64String(nonce),
            CipherText = Convert.ToBase64String(cipherText),
            Tag = Convert.ToBase64String(tag),
        };

        return JsonSerializer.Serialize(bundle, FileJson);
    }

    /// <summary>
    /// Расшифровывает файл обмена внутренним ключом и возвращает содержащиеся в нём записи.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// Файл не является файлом обмена либо повреждён (не прошёл проверку целостности).
    /// </exception>
    public static List<PasswordEntry> Import(string fileContent)
    {
        ExchangeBundle? bundle;
        try
        {
            bundle = JsonSerializer.Deserialize<ExchangeBundle>(fileContent);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("Файл обмена повреждён или имеет неверный формат.");
        }

        if (bundle is null || bundle.Magic != FormatMagic)
            throw new InvalidDataException("Это не файл обмена менеджера паролей.");

        byte[] plaintext;
        try
        {
            plaintext = CryptoService.Decrypt(
                Convert.FromBase64String(bundle.Nonce),
                Convert.FromBase64String(bundle.CipherText),
                Convert.FromBase64String(bundle.Tag),
                ExchangeKey);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            // Неверный/повреждённый шифртекст, испорченный Base64 или неверные размеры полей.
            throw new InvalidDataException("Файл обмена повреждён (не прошёл проверку целостности).");
        }

        return JsonSerializer.Deserialize<List<PasswordEntry>>(plaintext, PayloadJson) ?? new();
    }

    /// <summary>Экспорт записей в CSV (открытый текст, с заголовком; разделитель — запятая).</summary>
    public static string ExportCsv(IEnumerable<PasswordEntry> entries)
    {
        var sb = new StringBuilder();
        sb.Append("ResourceName,Environment,ConnectionType,Address,RdpPort,Username,Password,Notes\r\n");

        foreach (var e in entries)
        {
            sb.Append(Csv(e.ResourceName)).Append(',');
            sb.Append(Csv(e.Environment)).Append(',');
            sb.Append(Csv(e.ConnectionType.ToString())).Append(',');
            sb.Append(Csv(e.Address)).Append(',');
            sb.Append(e.RdpPort).Append(',');
            sb.Append(Csv(e.Username)).Append(',');
            sb.Append(Csv(e.Password)).Append(',');
            sb.Append(Csv(e.Notes)).Append("\r\n");
        }

        return sb.ToString();
    }

    /// <summary>Экранирование одного поля по правилам CSV (RFC 4180).</summary>
    private static string Csv(string? value)
    {
        value ??= "";
        if (value.IndexOfAny(new[] { '"', ',', '\n', '\r' }) >= 0)
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }
}