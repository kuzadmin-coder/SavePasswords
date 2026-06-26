using PasswordManager.Core.Models;
using PasswordManager.Core.Services;
using Xunit;

namespace PasswordManager.Tests;

public class ExchangeServiceTests
{
    [Fact]
    public void ExportThenImport_RoundTripsEntries()
    {
        var entries = new[]
        {
            new PasswordEntry
            {
                ResourceName = "Billing API",
                Environment = "Prod",
                ConnectionType = ConnectionType.Url,
                Address = "https://billing.example.com",
                Username = "svc",
                Password = "hunter2",
                Notes = "primary",
            },
            new PasswordEntry
            {
                ResourceName = "DB host",
                Environment = "Stage",
                ConnectionType = ConnectionType.Machine,
                Address = "db01.corp.local",
                RdpPort = 3390,
                Username = "admin",
                Password = "p",
            },
        };

        var text = ExchangeService.Export(entries);
        var imported = ExchangeService.Import(text);

        Assert.Equal(2, imported.Count);

        var billing = imported.Single(e => e.ResourceName == "Billing API");
        Assert.Equal(ConnectionType.Url, billing.ConnectionType);
        Assert.Equal("https://billing.example.com", billing.Address);
        Assert.Equal("hunter2", billing.Password);
        Assert.Equal("primary", billing.Notes);

        var db = imported.Single(e => e.ResourceName == "DB host");
        Assert.Equal(ConnectionType.Machine, db.ConnectionType);
        Assert.Equal(3390, db.RdpPort);
    }

    [Fact]
    public void ExchangeFile_DoesNotDependOnMasterPassword()
    {
        // Файл обмена шифруется встроенным ключом, а не мастер-паролем,
        // поэтому Export/Import не получают пароль вовсе — этот тест фиксирует,
        // что перенос между пользователями с разными паролями возможен.
        var entry = new PasswordEntry { ResourceName = "X", Password = "secret" };

        var text = ExchangeService.Export(new[] { entry });
        var imported = Assert.Single(ExchangeService.Import(text));

        Assert.Equal("secret", imported.Password);
    }

    [Fact]
    public void ExchangeFile_HidesPlaintext()
    {
        var entry = new PasswordEntry
        {
            ResourceName = "SECRETNAME",
            Address = "SECRETADDRESS",
            Password = "SECRETPASS",
        };

        var text = ExchangeService.Export(new[] { entry });

        Assert.DoesNotContain("SECRETNAME", text);
        Assert.DoesNotContain("SECRETADDRESS", text);
        Assert.DoesNotContain("SECRETPASS", text);
    }

    [Fact]
    public void Import_RejectsNonExchangeFile()
    {
        Assert.Throws<InvalidDataException>(() => ExchangeService.Import("{\"hello\":\"world\"}"));
    }

    [Fact]
    public void Import_RejectsTamperedFile()
    {
        // Правильная метка формата, но содержимое не пройдёт проверку целостности AES-GCM.
        var bogus =
            "{\"Magic\":\"PMX1\",\"Version\":1," +
            "\"Nonce\":\"AAAAAAAAAAAAAAAA\"," +          // 12 нулевых байт
            "\"CipherText\":\"AAAA\"," +
            "\"Tag\":\"AAAAAAAAAAAAAAAAAAAAAA==\"}";     // 16 нулевых байт

        Assert.Throws<InvalidDataException>(() => ExchangeService.Import(bogus));
    }

    [Fact]
    public void ExportCsv_EscapesSpecialCharacters()
    {
        var entries = new[]
        {
            new PasswordEntry
            {
                ResourceName = "Acme, Inc",
                Environment = "Prod",
                ConnectionType = ConnectionType.Url,
                Address = "https://a.example.com",
                Username = "user",
                Password = "p\"wd",
                Notes = "line1\nline2",
            },
        };

        var csv = ExchangeService.ExportCsv(entries);

        Assert.Contains("ResourceName,Environment,ConnectionType,Address,RdpPort,Username,Password,Notes", csv);
        Assert.Contains("\"Acme, Inc\"", csv);   // запятая → в кавычках
        Assert.Contains("\"p\"\"wd\"", csv);       // кавычка → удвоена
        Assert.Contains("\"line1\nline2\"", csv);  // перевод строки → в кавычках
    }
}