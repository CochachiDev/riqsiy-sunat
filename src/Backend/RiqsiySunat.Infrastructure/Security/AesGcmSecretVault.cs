using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.Security;

/// <summary>
/// Bóveda de secretos SUNAT usando AES-256-GCM autenticado (nonce de 12 bytes + tag de 16 bytes por valor).
/// Formato almacenado: v1:{base64(nonce + tag + ciphertext)}
/// </summary>
public class AesGcmSecretVault : ISecretVault
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const string Prefix = "v1:";
    private readonly byte[] _masterKey;

    public AesGcmSecretVault(IConfiguration configuration)
    {
        var base64Key = configuration["Vault:MasterKey"]
            ?? throw new InvalidOperationException("Vault:MasterKey is not configured.");

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(base64Key);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("Vault:MasterKey must be a valid Base64 string of 32 bytes (256-bit).", ex);
        }

        if (decoded.Length != 32)
            throw new InvalidOperationException("Vault:MasterKey must be exactly 32 bytes (256-bit).");

        _masterKey = decoded;
    }

    public string Encrypt(string plainText)
    {
        ArgumentNullException.ThrowIfNull(plainText);

        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using var aesGcm = new AesGcm(_masterKey, TagSize);
        aesGcm.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var combined = new byte[NonceSize + TagSize + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, combined, NonceSize, TagSize);
        Buffer.BlockCopy(cipherBytes, 0, combined, NonceSize + TagSize, cipherBytes.Length);

        return Prefix + Convert.ToBase64String(combined);
    }

    public string Decrypt(string cipherText)
    {
        if (string.IsNullOrWhiteSpace(cipherText) || !cipherText.StartsWith(Prefix, StringComparison.Ordinal))
            throw new CryptographicException("Formato de secreto cifrado inválido.");

        var combined = Convert.FromBase64String(cipherText[Prefix.Length..]);
        if (combined.Length < NonceSize + TagSize)
            throw new CryptographicException("Payload cifrado corrupto.");

        var nonce = combined.AsSpan(0, NonceSize);
        var tag = combined.AsSpan(NonceSize, TagSize);
        var cipherBytes = combined.AsSpan(NonceSize + TagSize);
        var plainBytes = new byte[cipherBytes.Length];

        using var aesGcm = new AesGcm(_masterKey, TagSize);
        aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);

        return Encoding.UTF8.GetString(plainBytes);
    }
}
