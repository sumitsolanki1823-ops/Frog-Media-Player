using System.Security.Cryptography;
using FrogPlayer.Infrastructure.Updates;
using Xunit;

namespace FrogPlayer.UnitTests;

public sealed class UpdateSystemTests
{
    [Theory]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("1.0.0", "2.0.0", true)]
    [InlineData("2.0.0", "1.0.0", false)]
    public void UpdateAvailability_UsesSemanticVersionComparison(
        string installed,
        string latest,
        bool expected)
    {
        var availability = new UpdateAvailability(
            new UpdateManifest { LatestVersion = latest },
            Version.Parse(installed),
            Version.Parse(latest));

        Assert.Equal(expected, availability.IsUpdateAvailable);
    }

    [Fact]
    public async Task Sha256Verifier_AcceptsMatchingFile()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllBytesAsync(path, new byte[] { 1, 2, 3, 4 });
        var expected = Convert.ToHexString(SHA256.HashData(new byte[] { 1, 2, 3, 4 }));

        await new UpdateIntegrityVerifier().VerifySha256Async(path, expected, CancellationToken.None);

        File.Delete(path);
    }

    [Fact]
    public async Task Sha256Verifier_RejectsModifiedFile()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllBytesAsync(path, new byte[] { 1, 2, 3, 4 });

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new UpdateIntegrityVerifier().VerifySha256Async(
                path,
                Convert.ToHexString(SHA256.HashData(new byte[] { 9, 9, 9 })),
                CancellationToken.None));

        File.Delete(path);
    }
}
