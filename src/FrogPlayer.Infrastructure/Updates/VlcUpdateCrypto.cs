using System.Security.Cryptography;
using System.Text;

namespace FrogPlayer.Infrastructure.Updates;

/// <summary>
/// Integrity and detached-signature helpers for VLC-style updates (mirrors src/misc/update_crypto.c).
/// </summary>
public static class VlcUpdateCrypto
{
    public static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    public static async Task<bool> VerifyFileSha256Async(
        string filePath,
        string expectedSha256Hex,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedSha256Hex);

        var actual = await ComputeFileSha256Async(filePath, cancellationToken).ConfigureAwait(false);
        var expectedBytes = Encoding.ASCII.GetBytes(expectedSha256Hex.Trim().ToUpperInvariant());
        var actualBytes = Encoding.ASCII.GetBytes(actual.ToUpperInvariant());
        return expectedBytes.Length == actualBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    public static async Task<bool> VerifyFileRsaSignatureAsync(
        string filePath,
        string signatureBase64,
        string publicKeyPem,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(signatureBase64);
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKeyPem);

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(signatureBase64.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        using var rsa = RSA.Create();
        rsa.ImportFromPem(publicKeyPem);

        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return rsa.VerifyHash(hash, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    public static bool TryExtractSha256FromSidecar(string sidecarText, string? targetFileName, out string sha256Hex)
    {
        sha256Hex = string.Empty;
        if (string.IsNullOrWhiteSpace(sidecarText))
        {
            return false;
        }

        var lines = sidecarText.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            // Support both raw 64-hex hash and standard sha256sum format: "<hash>  <filename>"
            var parts = line.Split([' ', '\t', '*'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts[0].Length != 64 || !parts[0].All(Uri.IsHexDigit))
            {
                continue;
            }

            if (parts.Length == 1 ||
                string.IsNullOrWhiteSpace(targetFileName) ||
                parts[^1].EndsWith(targetFileName, StringComparison.OrdinalIgnoreCase))
            {
                sha256Hex = parts[0].ToUpperInvariant();
                return true;
            }
        }

        return false;
    }
}
