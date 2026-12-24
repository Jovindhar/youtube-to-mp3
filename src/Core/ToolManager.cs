using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace YouTubeToMp3.Core;

/// <summary>
/// Fetches yt-dlp, FFmpeg, Deno and MusicBrainz Picard from their official GitHub releases, checks
/// each against its SHA-256, and keeps yt-dlp current because YouTube changes often.
/// </summary>
public sealed class ToolManager(string folder, HttpClient http)
{
    private const string YtDlpBase = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
    // The unpacked build starts faster than the single .exe, which re-extracts itself for every video.
    private const string YtDlpZip = "yt-dlp_win.zip";
    private const string FfmpegBase = "https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/";
    private const string FfmpegZip = "ffmpeg-master-latest-win64-gpl-shared.zip";
    private const string DenoUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";

    // One fixed version, because SongFixer relies on how Picard behaves when nobody is there to answer it.
    // Before changing it, check that the new version still names songs when run that way.
    private const string PicardName = "MusicBrainz-Picard-3.0.6.exe";
    private const string PicardUrl = "https://github.com/metabrainz/picard/releases/download/release-3.0.6/" + PicardName;
    private const string PicardHash = "832f9990c97217571821ae5136c73b6aee77f0f8f44a1d4007d4d5ab34f6ecf7";

    private const int MaxAttempts = 5;
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan YtDlpCheckEvery = TimeSpan.FromHours(20);
    private static readonly TimeSpan DenoMaxAge = TimeSpan.FromDays(60);

    public string YtDlp => Path.Combine(folder, "yt-dlp", "yt-dlp.exe");
    public string Deno => Path.Combine(folder, "deno.exe");
    public string FfmpegFolder => Path.Combine(folder, "ffmpeg");
    public string Picard => Path.Combine(folder, "picard", PicardName);
    private string CheckedStamp => Path.Combine(folder, "yt-dlp.sha256");

    private bool HasFfmpeg => File.Exists(Path.Combine(FfmpegFolder, "ffmpeg.exe"))
                           && File.Exists(Path.Combine(FfmpegFolder, "ffprobe.exe"));

    public bool Ready => File.Exists(YtDlp) && File.Exists(Deno) && HasFfmpeg;

    public async Task EnsureAsync(IProgress<string> status, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);

        if (!File.Exists(YtDlp)) await UpdateYtDlpAsync(status, ct);
        else if (IsOlderThan(CheckedStamp, YtDlpCheckEvery))
            await TryRefresh(() => UpdateYtDlpAsync(status, ct));

        if (!HasFfmpeg) await InstallFfmpegAsync(status, ct);

        if (!File.Exists(Deno)) await InstallDenoAsync(status, ct);
        else if (IsOlderThan(Deno, DenoMaxAge))
            await TryRefresh(() => InstallDenoAsync(status, ct));
    }

    public async Task EnsurePicardAsync(IProgress<string> status, CancellationToken ct)
    {
        if (File.Exists(Picard)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Picard)!);
        var temp = await DownloadAsync(PicardUrl, PicardHash, "Picard (first time only)", status, ct);
        File.Move(temp, Picard, true);
    }

    // An update that fails must not stop someone whose installed copy still works.
    private static async Task TryRefresh(Func<Task> update)
    {
        try { await update(); }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException) { }
    }

    private static bool IsOlderThan(string file, TimeSpan age) =>
        !File.Exists(file) || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > age;

    private async Task UpdateYtDlpAsync(IProgress<string> status, CancellationToken ct)
    {
        status.Report("Checking for downloader updates…");
        var expected = FindHash(await GetTextAsync(YtDlpBase + "SHA2-256SUMS", ct), YtDlpZip);
        if (!File.Exists(YtDlp) || !File.Exists(CheckedStamp) || await File.ReadAllTextAsync(CheckedStamp, ct) != expected)
        {
            var zip = await DownloadAsync(YtDlpBase + YtDlpZip, expected, "downloader", status, ct);
            status.Report("Unpacking downloader…");
            await Task.Run(() => ReplaceFolder(Path.GetDirectoryName(YtDlp)!, zip,
                (archive, staging) => archive.ExtractToDirectory(staging)), ct);
        }
        // Rewritten even when unchanged: its time records when the last check was made.
        await File.WriteAllTextAsync(CheckedStamp, expected, ct);
    }

    /// <summary>Unpacks beside the old copy and swaps at the end, so an interruption leaves the old one usable.</summary>
    private static void ReplaceFolder(string target, string zip, Action<ZipArchive, string> extract)
    {
        var staging = target + ".new";
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        Directory.CreateDirectory(staging);
        using (var archive = ZipFile.OpenRead(zip)) extract(archive, staging);
        if (Directory.Exists(target)) Directory.Delete(target, true);
        Directory.Move(staging, target);
        File.Delete(zip);
    }

    private async Task InstallFfmpegAsync(IProgress<string> status, CancellationToken ct)
    {
        var expected = FindHash(await GetTextAsync(FfmpegBase + "checksums.sha256", ct), FfmpegZip);
        var zip = await DownloadAsync(FfmpegBase + FfmpegZip, expected, "MP3 converter", status, ct);
        status.Report("Unpacking MP3 converter…");
        await Task.Run(() => ReplaceFolder(FfmpegFolder, zip, (archive, staging) =>
        {
            foreach (var entry in archive.Entries)
                if (entry.FullName.Contains("/bin/") && entry.Name != "" && entry.Name != "ffplay.exe")
                    entry.ExtractToFile(Path.Combine(staging, Path.GetFileName(entry.Name)));
        }), ct);
    }

    private async Task InstallDenoAsync(IProgress<string> status, CancellationToken ct)
    {
        var expected = FindHash(await GetTextAsync(DenoUrl + ".sha256sum", ct), null);
        var zip = await DownloadAsync(DenoUrl, expected, "YouTube helper", status, ct);
        status.Report("Unpacking YouTube helper…");
        await Task.Run(() =>
        {
            var temp = Deno + ".new";
            using (var archive = ZipFile.OpenRead(zip))
                (archive.GetEntry("deno.exe") ?? throw new InvalidDataException("deno.exe is missing from its download."))
                    .ExtractToFile(temp, true);
            File.SetLastWriteTimeUtc(temp, DateTime.UtcNow);
            File.Move(temp, Deno, true);
            File.Delete(zip);
        }, ct);
    }

    /// <summary>Reads a SHA-256 from a checksum list; with no file name, takes the only hash in it.</summary>
    public static string FindHash(string sums, string? fileName)
    {
        foreach (var line in sums.Split('\n'))
        {
            var match = Regex.Match(line, @"\b[0-9a-fA-F]{64}\b");
            if (match.Success && (fileName is null || line[(match.Index + 64)..].Trim().TrimStart('*') == fileName))
                return match.Value.ToLowerInvariant();
        }
        throw new InvalidDataException($"No checksum was published for {fileName ?? "the download"}.");
    }

    private async Task<string> GetTextAsync(string url, CancellationToken ct)
    {
        try { return await http.GetStringAsync(url, ct); }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested) { throw new IOException("The connection timed out.", e); }
    }

    /// <summary>
    /// Downloads a file, continuing from where it stopped when the connection drops or the app is closed.
    /// </summary>
    private async Task<string> DownloadAsync(string url, string expectedHash, string label, IProgress<string> status, CancellationToken ct)
    {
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
                await ContinueDownloadAsync(url, part, label, status, ct);
                break;
            }
            catch (Exception e) when (e is HttpRequestException or IOException && attempt < MaxAttempts)
            {
                if (LengthOf(part) > before) attempt = 0; // a slow connection that still gets somewhere may go on
                status.Report($"Connection lost. Trying to continue with {label}…");
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }

        if (await HashAsync(part, ct) != expectedHash)
        {
            File.Delete(part);
            throw new InvalidDataException($"The {label} download was damaged. Please try again.");
        }
        return part;
    }

    private async Task ContinueDownloadAsync(string url, string part, string label, IProgress<string> status, CancellationToken ct)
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
