using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace YouTubeToMp3.Core;

/// <summary>
/// Downloads large files over connections that may be slow or drop out, continuing from where a
/// download stopped, also when the app was closed in between.
/// </summary>
public sealed class ResumableDownload(HttpClient http, string folder)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Downloads a file, checks it against its SHA-256 and returns where it was put.</summary>
    public async Task<string> GetAsync(string url, string expectedHash, string label, IProgress<string> status, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        // Named by its hash, so an unfinished download is only ever continued with the same file.
        var name = Path.GetFileName(new Uri(url).AbsolutePath);
        var part = Path.Combine(folder, $"{name}-{expectedHash[..12]}.part");
        foreach (var old in Directory.EnumerateFiles(folder, name + "*.part"))
            if (old != part) File.Delete(old);

        for (var attempt = 1; ; attempt++)
        {
            var before = LengthOf(part);
            try
            {
                await ContinueAsync(url, part, label, status, ct);
                break;
            }
            catch (Exception e) when (e is HttpRequestException or IOException && attempt < MaxAttempts)
            {
                if (LengthOf(part) > before) attempt = 0; // a slow connection that still gets somewhere may go on
                status.Report($"Connection lost. Trying to continue with {label}…");
                await Task.Delay(RetryDelay, ct);
            }
        }

        if (await HashAsync(part, ct) != expectedHash)
        {
            File.Delete(part);
            throw new InvalidDataException($"The {label} download was damaged. Please try again.");
        }
        return part;
    }

    private async Task ContinueAsync(string url, string part, string label, IProgress<string> status, CancellationToken ct)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            stall.CancelAfter(StallTimeout);
            var done = LengthOf(part);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (done > 0) request.Headers.Range = new RangeHeaderValue(done, null);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token);
            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) return; // nothing left to get
            response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.PartialContent) done = 0;

            var total = done + (response.Content.Headers.ContentLength ?? 0);
            await using var source = await response.Content.ReadAsStreamAsync(stall.Token);
            await using var target = new FileStream(part, done > 0 ? FileMode.Append : FileMode.Create);
            var buffer = new byte[1 << 17];
            var lastPercent = -1L;
            int read;
            while ((read = await source.ReadAsync(buffer, stall.Token)) > 0)
            {
                stall.CancelAfter(StallTimeout);
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                var percent = total > 0 ? done * 100 / total : 0;
                if (percent == lastPercent) continue;
                lastPercent = percent;
                status.Report($"Getting {label}: {percent}% of {total / 1_000_000} MB");
            }
        }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new IOException("The connection timed out.", e);
        }
    }

    private static long LengthOf(string file) => File.Exists(file) ? new FileInfo(file).Length : 0;

    private static async Task<string> HashAsync(string file, CancellationToken ct)
    {
        await using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }
}
