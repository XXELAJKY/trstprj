using System.Net;
using System.Security.Cryptography;
using System.Text;
using EzDiag.Core.Updates;

namespace EzDiag.Core.Tests;

public class UpdateTests : IDisposable
{
    private static readonly Uri Feed = new("https://github.com/moj-ucet/moj-program-vydania/releases/download/latest-build");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ezdiag-upd-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [InlineData("0.3.0", "0.2.2", true)]
    [InlineData("0.10.0", "0.9.9", true)]
    [InlineData("1.0", "0.99.99", true)]
    [InlineData("v0.3.1", "0.3.0+abc", true)]
    [InlineData("0.2.2", "0.2.2", false)]
    [InlineData("0.2.1", "0.2.2", false)]
    [InlineData("x", "0.2.2", false)]
    public void Version_comparison_is_numeric(string candidate, string current, bool newer) =>
        Assert.Equal(newer, AppVersion.IsNewer(candidate, current));

    [Theory]
    [InlineData("""{"version":"0.3.0","file":"a.exe"}""")]
    [InlineData("""{"version":"0.3.0","file":"..\\a.exe","sha256":"0000000000000000000000000000000000000000000000000000000000000000"}""")]
    [InlineData("""{"version":"0.3.0","file":"a.exe","sha256":"zz"}""")]
    [InlineData("""{"version":"nová","file":"a.exe","sha256":"0000000000000000000000000000000000000000000000000000000000000000"}""")]
    [InlineData("nie je json")]
    public void Invalid_manifest_is_rejected(string json) => Assert.Null(UpdateManifest.Parse(json));

    [Fact]
    public async Task Newer_version_is_downloaded_and_verified()
    {
        var exe = Encoding.ASCII.GetBytes("MZ nová verzia");
        using var http = new HttpClient(new FakeFeed(Manifest("0.3.0", exe), exe));
        var result = await new UpdateChecker(http, Feed, "0.2.2", _dir).CheckAndDownloadAsync();

        Assert.Equal(UpdateOutcome.Ready, result.Outcome);
        Assert.Equal("0.3.0", result.Version);
        Assert.Equal(exe, File.ReadAllBytes(result.FilePath!));
        Assert.EndsWith("eZdravieDiagnostika-0.3.0.exe", result.FilePath);
    }

    [Fact]
    public async Task Same_version_is_up_to_date_without_download()
    {
        var exe = Encoding.ASCII.GetBytes("MZ");
        var feed = new FakeFeed(Manifest("0.2.2", exe), exe);
        using var http = new HttpClient(feed);
        var result = await new UpdateChecker(http, Feed, "0.2.2", _dir).CheckAndDownloadAsync();

        Assert.Equal(UpdateOutcome.UpToDate, result.Outcome);
        Assert.Equal(["/moj-ucet/moj-program-vydania/releases/download/latest-build/latest.json"], feed.Requested);
    }

    [Fact]
    public async Task Tampered_file_is_rejected_and_deleted()
    {
        var exe = Encoding.ASCII.GetBytes("MZ pôvodná");
        using var http = new HttpClient(new FakeFeed(Manifest("0.3.0", exe), Encoding.ASCII.GetBytes("MZ podvrhnutá")));
        var result = await new UpdateChecker(http, Feed, "0.2.2", _dir).CheckAndDownloadAsync();

        Assert.Equal(UpdateOutcome.Failed, result.Outcome);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task Network_error_is_reported_not_thrown()
    {
        using var http = new HttpClient(new FakeFeed(null, []));
        var result = await new UpdateChecker(http, Feed, "0.2.2", _dir).CheckAndDownloadAsync();
        Assert.Equal(UpdateOutcome.Failed, result.Outcome);
    }

    [Fact]
    public void Http_feed_is_refused() =>
        Assert.Throws<ArgumentException>(() => new UpdateChecker(new HttpClient(), new Uri("http://example.invalid/"), "0.1.0", _dir));

    private static string Manifest(string version, byte[] exe) =>
        $$"""{"version":"{{version}}","file":"eZdravieDiagnostika.exe","sha256":"{{Convert.ToHexString(SHA256.HashData(exe)).ToLowerInvariant()}}","size":{{exe.Length}}}""";

    private sealed class FakeFeed(string? manifest, byte[] exe) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Requested.Add(path);
            if (manifest is null)
                throw new HttpRequestException("bez pripojenia");
            var response = path.EndsWith("/latest.json", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(manifest) }
                : path.EndsWith("/eZdravieDiagnostika.exe", StringComparison.Ordinal)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(exe) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            return Task.FromResult(response);
        }
    }
}
