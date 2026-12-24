using BlatmetroBrowser;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

var bytes = "Blatmetro Browser installer test"u8.ToArray();
var hash = "sha256:" + Convert.ToHexString(SHA256.HashData(bytes));
var version = new Version(0, 4, 8);
var fileName = "BlatmetroBrowser-Setup-0.4.10-x64.exe";
var url = $"https://github.com/{BrowserUpdater.Repository}/releases/download/v0.4.10/{fileName}";
var metadata = JsonSerializer.SerializeToUtf8Bytes(new
{
    tag_name = "v0.4.10", draft = false, prerelease = false,
    assets = new[] { new { name = fileName, state = "uploaded", size = bytes.Length, digest = hash, browser_download_url = url } }
});

void Assert(bool ok, string message)
{
    if (!ok) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
async Task Throws<T>(Func<Task> run, string name) where T : Exception
{
    try { await run(); }
    catch (T) { Console.WriteLine("PASS " + name); return; }
    throw new Exception(name);
}
var path = Directory.CreateTempSubdirectory("blatmetro-update-checks-").FullName;
var progress = new InlineProgress();
var parsed = BrowserUpdater.ParseRelease(metadata, version)!;
Assert(parsed.Version == new Version(0, 4, 10), "numeric version comparison");
Assert(BrowserUpdater.ParseRelease(metadata, parsed.Version) == null, "same version");
Assert(BrowserUpdater.ParseRelease(metadata, new Version(0, 5, 0)) == null, "no downgrade");
foreach (var (find, replace) in new[] { (hash, ""), ("github.com", "example.org"), ("v0.4.10", "v0.4.10-beta"), ("false", "true"), ("uploaded", "pending") })
{
    var invalid = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(metadata).Replace(find, replace));
    await Throws<InvalidDataException>(() => Task.FromResult(BrowserUpdater.ParseRelease(invalid, version)), "reject " + replace);
}
using var client = new BrowserUpdater(new TestTransport(request =>
{
    if (request.RequestUri!.AbsoluteUri == BrowserUpdater.Latest) return new(HttpStatusCode.OK) { Content = new ByteArrayContent(metadata) };
    if (request.RequestUri.AbsoluteUri == url) return new(HttpStatusCode.Found) { Headers = { Location = new("https://release-assets.githubusercontent.com/test") } };
    return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
}));
var release = (await client.CheckAsync(version, default))!;
using (var verified = await client.DownloadAsync(release, path, progress, default))
{
    Assert(progress.Value == 100, "progress");
    await Throws<IOException>(() => File.WriteAllTextAsync(Directory.GetFiles(path).Single(), "replacement"), "locked after hash verification");
}
await Throws<InvalidDataException>(() => client.DownloadAsync(release with { Digest = new string('0', 64) }, path, progress, default), "SHA-256 mismatch");
await Throws<InvalidDataException>(() => client.DownloadAsync(release with { Size = bytes.Length + 1 }, path, progress, default), "truncation");
using var wrongRedirect = new BrowserUpdater(new TestTransport(_ => new(HttpStatusCode.Redirect) { Headers = { Location = new("https://example.org/file.exe") } }));
await Throws<InvalidDataException>(() => wrongRedirect.DownloadAsync(release, path, progress, default), "unknown redirect");
using var cancel = new CancellationTokenSource();
progress.OnReport = cancel.Cancel;
await Throws<OperationCanceledException>(() => client.DownloadAsync(release, path, progress, cancel.Token), "cancel during transfer");
Assert(!Directory.EnumerateFileSystemEntries(path).Any(), "cleanup");
if (args.Contains("--live"))
{
    using var live = new BrowserUpdater();
    var current = await live.CheckAsync(new Version(0, 0, 0), default) ?? throw new InvalidOperationException();
    Console.WriteLine($"Latest {current.Version}, {current.Size} bytes");
    using var verified = await live.DownloadAsync(current, path, new InlineProgress(), default);
    Console.WriteLine($"PASS live download SHA-256 {current.Digest}");
}
Directory.Delete(path);

sealed class InlineProgress : IProgress<int>
{
    public Action? OnReport;
    public int Value;
    public void Report(int value) { Value = value; OnReport?.Invoke(); }
}
sealed class TestTransport(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
        Task.FromResult(respond(request));
}
