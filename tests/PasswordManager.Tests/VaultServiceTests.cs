using System.Text.Json;
using PasswordManager.Core.Crypto;
using PasswordManager.Core.Models;
using PasswordManager.Core.Services;
using Xunit;

namespace PasswordManager.Tests;

public class VaultServiceTests : IDisposable
{
    private readonly string _path =
        Path.Combine(Path.GetTempPath(), "pmtest_" + Guid.NewGuid().ToString("N") + ".pmv");

    [Fact]
    public void CreateThenReopen_PreservesData()
    {
        var vault = new VaultService(_path);
        vault.Create("master");
        vault.Data.Entries.Add(new PasswordEntry
        {
            ResourceName = "Billing API",
            Environment = "Prod",
            ConnectionType = ConnectionType.Url,
            Address = "https://billing.example.com",
            Username = "svc",
            Password = "hunter2",
        });
        vault.Save();

        var reopened = new VaultService(_path);
        reopened.Open("master");

        var entry = Assert.Single(reopened.Data.Entries);
        Assert.Equal("Billing API", entry.ResourceName);
        Assert.Equal("Prod", entry.Environment);
        Assert.Equal(ConnectionType.Url, entry.ConnectionType);
        Assert.Equal("https://billing.example.com", entry.Address);
        Assert.Equal("hunter2", entry.Password);
    }

    [Fact]
    public void MachineEntry_PreservesRdpPort()
    {
        var vault = new VaultService(_path);
        vault.Create("master");
        vault.Data.Entries.Add(new PasswordEntry
        {
            ResourceName = "DB host",
            Environment = "Stage",
            ConnectionType = ConnectionType.Machine,
            Address = "db01.corp.local",
            RdpPort = 3390,
            Username = "admin",
            Password = "p",
        });
        vault.Save();

        var reopened = new VaultService(_path);
        reopened.Open("master");
        var entry = Assert.Single(reopened.Data.Entries);

        Assert.Equal(ConnectionType.Machine, entry.ConnectionType);
        Assert.Equal(3390, entry.RdpPort);
        Assert.Equal("db01.corp.local", entry.Address);
    }

    [Fact]
    public void Open_WithWrongPassword_ThrowsInvalidPassword()
    {
        new VaultService(_path).Create("correct-horse");

        var reopened = new VaultService(_path);
        Assert.Throws<InvalidPasswordException>(() => reopened.Open("wrong"));
    }

    [Fact]
    public void ChangeMasterPassword_RequiresNewPasswordToOpen()
    {
        var vault = new VaultService(_path);
        vault.Create("old-pw");
        vault.ChangeMasterPassword("new-pw");

        Assert.Throws<InvalidPasswordException>(() => new VaultService(_path).Open("old-pw"));

        var reopened = new VaultService(_path);
        reopened.Open("new-pw"); // should not throw
        Assert.True(reopened.IsOpen);
    }

    [Fact]
    public void OnDisk_FileContainsNoPlaintext()
    {
        var vault = new VaultService(_path);
        vault.Create("master");
        vault.Data.Entries.Add(new PasswordEntry
        {
            ResourceName = "SECRETNAME",
            Address = "SECRETADDRESS",
            Password = "SECRETPASS",
        });
        vault.Save();

        var raw = File.ReadAllText(_path);
        Assert.DoesNotContain("SECRETNAME", raw);
        Assert.DoesNotContain("SECRETADDRESS", raw);
        Assert.DoesNotContain("SECRETPASS", raw);
    }

    [Fact]
    public void Create_WritesArgon2idMetadata()
    {
        new VaultService(_path).Create("master");

        var json = File.ReadAllText(_path);
        var file = JsonSerializer.Deserialize<EncryptedVaultFile>(json);

        Assert.NotNull(file);
        Assert.Equal(2, file.Version);
        Assert.Equal(CryptoService.KdfName, file.Kdf);
        Assert.Equal(CryptoService.DefaultIterations, file.Iterations);
        Assert.Equal(CryptoService.DefaultMemorySizeKb, file.MemorySizeKb);
        Assert.Equal(CryptoService.DefaultParallelism, file.Parallelism);
    }

    public void Dispose()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }
}
