using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using FrogPlayer.Core.Abstractions;
using FrogPlayer.Infrastructure.Updates;
using Xunit;

namespace FrogPlayer.UnitTests;

public sealed class VlcUpdateEngineTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "FrogVlcUpdateTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Parser_ReadsValidThreeAndFourPartVlcStatusFiles()
    {
        var hash = Convert.ToHexString(SHA256.HashData("payload"u8));
        var raw = $"1.2.3.4\nhttps://example.com/FrogSetup.exe\nSHA256: {hash}\nCritical security fix and faster playback.\n";

        var release = VlcUpdateStatusParser.Parse(raw);

        Assert.Equal(1, release.Major);
        Assert.Equal(2, release.Minor);
        Assert.Equal(3, release.Revision);
        Assert.Equal(4, release.Extra);
        Assert.Equal("1.2.3.4", release.FormattedVersion);
        Assert.Equal("https://example.com/FrogSetup.exe", release.DownloadUrl);
        Assert.Equal(hash, release.ExpectedSha256);
        Assert.Contains("security fix", release.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("invalid\nhttps://example.com/a.exe\nNotes")]
    [InlineData("1.0.0\nhttp://example.com/insecure.exe\nNotes")]
    [InlineData("1.0.0\nhttps://example.com/a.exe\n")]
    [InlineData("1.0.0\nhttps://example.com/a.exe\nSHA256: not-a-hash\nNotes")]
    public void Parser_RejectsMalformedOrInsecureStatusFiles(string raw)
    {
        Assert.Throws<InvalidDataException>(() => VlcUpdateStatusParser.Parse(raw));
    }

    [Theory]
    [InlineData("0.1.3", "0.1.3", false)]
    [InlineData("0.1.3", "0.1.4", true)]
    [InlineData("0.1.3.0", "0.1.3.1", true)]
    [InlineData("1.0.0", "0.9.9", false)]
    [InlineData("1.2.0", "2.0.0", true)]
    public void NeedUpgrade_MatchesVlcFourPartComparison(string installed, string latest, bool expected)
    {
        var v = Version.Parse(latest);
        var release = new VlcUpdateRelease(
            v.Major,
            v.Minor,
            v.Build,
            Math.Max(0, v.Revision),
            "https://example.com/app.exe",
            "Notes");

        Assert.Equal(expected, VlcUpdateStatusParser.NeedUpgrade(Version.Parse(installed), release));
    }

    [Fact]
    public async Task Engine_CheckDownloadAndVerify_SucceedsAndRejectsTamperedFiles()
    {
        Directory.CreateDirectory(_tempDir);
        var payload = Encoding.UTF8.GetBytes("FAKE-INSTALLER-PAYLOAD-FOR-TEST");
        var goodHash = Convert.ToHexString(SHA256.HashData(payload));
        var badHash = Convert.ToHexString(SHA256.HashData("DIFFERENT"u8));

        var statusBody = $"2.0.0\nhttps://updates.example.com/setup-frogplayer-win64.exe\nSHA256: {goodHash}\nMajor security update.\n";
        var statusHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(statusBody)));

        using var http = new HttpClient(new StubHttpHandler(req =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            if (url.EndsWith("status-win-x64", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(statusBody) };
            }

            if (url.EndsWith("status-win-x64.sha256", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{statusHash}  status-win-x64\n") };
            }

            if (url.EndsWith("setup-frogplayer-win64.exe", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var engine = new VlcUpdateEngine(http, isPackagedStoreBuild: false);
        var check = await engine.CheckAsync("https://updates.example.com/status");

        Assert.True(check.Succeeded);
        Assert.NotNull(check.Release);
        Assert.True(engine.NeedUpgrade(new Version(0, 1, 3, 0), check.Release));

        var reported = new List<double>();
        var progress = new Progress<VlcUpdateDownloadProgress>(p => reported.Add(p.Fraction));
        var okDownload = await engine.DownloadAndVerifyAsync(check.Release!, _tempDir, progress);
        Assert.True(okDownload.Succeeded);
        Assert.NotNull(okDownload.InstallerPath);
        Assert.True(File.Exists(okDownload.InstallerPath));

        // Tampered expected hash MUST fail and delete the downloaded file (like VLC's vlc_unlink)
        var tamperedRelease = check.Release! with { ExpectedSha256 = badHash };
        var badDownload = await engine.DownloadAndVerifyAsync(tamperedRelease, _tempDir);
        Assert.False(badDownload.Succeeded);
        Assert.False(File.Exists(okDownload.InstallerPath));
    }

    [Fact]
    public async Task Engine_CheckReturnsFailedResultOnHttpError()
    {
        using var http = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var engine = new VlcUpdateEngine(http, isPackagedStoreBuild: false);

        var result = await engine.CheckAsync("https://updates.example.com/status");
        Assert.False(result.Succeeded);
        Assert.Contains("404", result.ErrorMessage);
    }

    [Fact]
    public async Task Crypto_VerifyRsaSignature_ValidatesAndRejectsMismatch()
    {
        Directory.CreateDirectory(_tempDir);
        var file = Path.Combine(_tempDir, "pkg.exe");
        var data = Encoding.UTF8.GetBytes("signed-binary-content");
        await File.WriteAllBytesAsync(file, data);

        using var rsa = RSA.Create(2048);
        var pubPem = rsa.ExportSubjectPublicKeyInfoPem();
        var goodSig = Convert.ToBase64String(rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        var badSig = Convert.ToBase64String(rsa.SignData("other"u8, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        Assert.True(await VlcUpdateCrypto.VerifyFileRsaSignatureAsync(file, goodSig, pubPem));
        Assert.False(await VlcUpdateCrypto.VerifyFileRsaSignatureAsync(file, badSig, pubPem));
    }

    [Fact]
    public void StatusUrl_ResolvesArchitectureSuffix()
    {
        var resolved = VlcUpdateStatusParser.ResolveStatusUrl("https://updates.example.com/status");
        Assert.True(
            resolved.EndsWith("-win-x64", StringComparison.OrdinalIgnoreCase) ||
            resolved.EndsWith("-win-arm64", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("https://updates.example.com/status-win-x64",
            VlcUpdateStatusParser.ResolveStatusUrl("https://updates.example.com/status-win-x64"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
