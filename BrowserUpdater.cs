using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace BlatmetroBrowser;

internal sealed class BrowserUpdater : IDisposable
{
    internal const string Repository = "Blatmetro-DOS-and-OS/Blatmetro-Browser-Chromium";
    internal const string Latest = $"https://api.github.com/repos/{Repository}/releases/latest";
    private readonly HttpClient _client;
    private const long MaxBytes = 1024L * 1024 * 1024;

    internal BrowserUpdater(HttpMessageHandler? handler = null)
    {
        _client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("BlatmetroBrowser/" + typeof(BrowserUpdater).Assembly.GetName().Version!.ToString(3));
    }

    internal sealed record Release(Version Version, Uri Url, long Size, string Digest);

    internal async Task<Release?> CheckAsync(Version installed, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var response = await _client.GetAsync(Latest, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(2_000_000, timeout.Token).ConfigureAwait(false);
        var data = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
        return ParseRelease(data, installed);
    }

    internal static Release? ParseRelease(byte[] data, Version installed)
    {
        try
        {
            using var json = JsonDocument.Parse(data);
            var root = json.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            var number = tag.StartsWith('v') ? tag[1..] : tag;
            if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean() ||
                !Version.TryParse(number, out var version) || version.Build < 0 || version.Revision >= 0 ||
                version.ToString() != number) throw new InvalidDataException("Некорректная версия релиза.");
            if (version <= installed) return null;

            var name = $"BlatmetroBrowser-Setup-{version}-x64.exe";
            var expected = $"https://github.com/{Repository}/releases/download/{tag}/{name}";
            var files = root.GetProperty("assets").EnumerateArray().Where(a =>
                a.GetProperty("name").GetString() == name).ToArray();
            if (files.Length != 1) throw new InvalidDataException("В релизе нет однозначно определённого установщика x64.");
            var file = files[0];
            if (file.GetProperty("state").GetString() != "uploaded" ||
                file.GetProperty("browser_download_url").GetString() != expected ||
                !file.GetProperty("size").TryGetInt64(out var size) || size is <= 0 or > MaxBytes)
                throw new InvalidDataException("Недопустимый адрес, статус или размер установщика.");
            if (!file.TryGetProperty("digest", out var digest) || digest.GetString() is not { } hash ||
                hash.Length != 71 || !hash.StartsWith("sha256:", StringComparison.Ordinal) ||
                !hash[7..].All(Uri.IsHexDigit))
                throw new InvalidDataException("GitHub не предоставил корректную сумму SHA-256. Установка заблокирована.");
            return new(version, new Uri(expected), size, hash[7..]);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("GitHub вернул некорректные данные релиза.", ex);
        }
    }

    private async Task<HttpResponseMessage> OpenAssetAsync(Uri source, CancellationToken token)
    {
        var uri = source;
        for (int i = 0; i < 4; i++)
        {
            var response = await _client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found or
                    HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
                {
                    response.EnsureSuccessStatusCode();
                    throw new InvalidDataException("Сервер вернул неполный ответ.");
                }
                if (response.Headers.Location is not { IsAbsoluteUri: true } next ||
                    next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo.Length != 0 ||
                    next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException("Перенаправление за пределы серверов GitHub заблокировано.");
                uri = next;
            }
        }
        throw new InvalidDataException("Слишком много перенаправлений при загрузке.");
    }

    internal async Task<VerifiedInstaller> DownloadAsync(Release release, string directory, IProgress<int> progress, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(20));
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        stall.CancelAfter(TimeSpan.FromSeconds(60));
        using var response = await OpenAssetAsync(release.Url, stall.Token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long length && length != release.Size)
            throw new InvalidDataException("Размер ответа отличается от указанного в релизе.");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"Blatmetro-{Guid.NewGuid():N}.exe");
        var created = false;
        try
        {
            await using (var source = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false))
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                created = true;
                var buffer = new byte[81920];
                long received = 0;
                int reported = -1;
                while (true)
                {
                    stall.CancelAfter(TimeSpan.FromSeconds(60));
                    var count = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                    if (count == 0) break;
                    received += count;
                    if (received > release.Size) throw new InvalidDataException("Превышен размер файла из релиза.");
                    await output.WriteAsync(buffer.AsMemory(0, count), stall.Token).ConfigureAwait(false);
                    var percent = (int)(received * 100 / release.Size);
                    if (percent != reported) progress.Report(reported = percent);
                }
                if (received != release.Size) throw new InvalidDataException("Загрузка прервана. Получена только часть файла.");
            }
            return await VerifiedInstaller.OpenAsync(path, release, deadline.Token).ConfigureAwait(false);
        }
        catch
        {
            if (created) TryDelete(path);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.WriteLine(e.Message); }
    }

    internal sealed class VerifiedInstaller : IDisposable
    {
        private readonly FileStream _file;
        private bool _started;
        private VerifiedInstaller(FileStream file) => _file = file;

        internal static async Task<VerifiedInstaller> OpenAsync(string path, Release release, CancellationToken token)
        {
            // Hold this read-only handle through CreateProcess. Windows denies replacement and writes.
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            try
            {
                var hash = await SHA256.HashDataAsync(file, token).ConfigureAwait(false);
                if (file.Length != release.Size || !CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(release.Digest)))
                    throw new InvalidDataException("Контрольная сумма SHA-256 не совпала. Установка заблокирована.");
                token.ThrowIfCancellationRequested();
                return new VerifiedInstaller(file);
            }
            catch
            {
                file.Dispose();
                throw;
            }
        }

        internal void Start()
        {
            if (!_file.CanRead || _started) throw new InvalidOperationException("Установщик больше не доступен.");
            using var process = Process.Start(new ProcessStartInfo(_file.Name)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(_file.Name)!
            }) ?? throw new InvalidOperationException("Не удалось запустить установщик.");
            _started = true;
        }

        public void Dispose()
        {
            _file.Dispose();
            if (!_started) TryDelete(_file.Name);
        }
    }

    public void Dispose() => _client.Dispose();
}
