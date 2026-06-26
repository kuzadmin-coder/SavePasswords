using System.Security.Cryptography;
using System.Text;
using PasswordManager.Core.Crypto;
using Xunit;

namespace PasswordManager.Tests;

public class CryptoServiceTests
{
    private const int TestIterations = 1;
    private const int TestMemorySizeKb = 1024;
    private const int TestParallelism = 1;

    [Fact]
    public void DeriveKey_IsDeterministic_AndCorrectLength()
    {
        var salt = new byte[CryptoService.SaltSize];
        var k1 = DeriveTestKey("master-pw", salt);
        var k2 = DeriveTestKey("master-pw", salt);

        Assert.Equal(k1, k2);
        Assert.Equal(CryptoService.KeySize, k1.Length);
    }

    [Fact]
    public void DeriveKey_DifferentPasswords_ProduceDifferentKeys()
    {
        var salt = new byte[CryptoService.SaltSize];
        var k1 = DeriveTestKey("password-a", salt);
        var k2 = DeriveTestKey("password-b", salt);

        Assert.NotEqual(k1, k2);
    }

    [Fact]
    public void EncryptDecrypt_RoundTrips()
    {
        var key = DeriveTestKey("pw", new byte[CryptoService.SaltSize]);
        var data = Encoding.UTF8.GetBytes("super secret payload 🤫");

        var (nonce, cipherText, tag) = CryptoService.Encrypt(data, key);
        var back = CryptoService.Decrypt(nonce, cipherText, tag, key);

        Assert.Equal(data, back);
        Assert.NotEqual(data, cipherText); // actually encrypted
    }

    [Fact]
    public void Decrypt_WithWrongKey_Throws()
    {
        var key = DeriveTestKey("right", new byte[CryptoService.SaltSize]);
        var wrong = DeriveTestKey("wrong", new byte[CryptoService.SaltSize]);

        var (nonce, cipherText, tag) = CryptoService.Encrypt(Encoding.UTF8.GetBytes("x"), key);

        Assert.ThrowsAny<CryptographicException>(
            () => CryptoService.Decrypt(nonce, cipherText, tag, wrong));
    }

    [Fact]
    public void Decrypt_WithTamperedCiphertext_Throws()
    {
        var key = DeriveTestKey("pw", new byte[CryptoService.SaltSize]);
        var (nonce, cipherText, tag) = CryptoService.Encrypt(Encoding.UTF8.GetBytes("hello"), key);

        cipherText[0] ^= 0xFF; // flip a bit

        Assert.ThrowsAny<CryptographicException>(
            () => CryptoService.Decrypt(nonce, cipherText, tag, key));
    }

    private static byte[] DeriveTestKey(string password, byte[] salt)
    {
        return CryptoService.DeriveKey(
            password,
            salt,
            TestIterations,
            TestMemorySizeKb,
            TestParallelism);
    }
}
