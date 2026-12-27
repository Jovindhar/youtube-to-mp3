using System.IO.Compression;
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

    // One fixed version each, because SongFixer relies on how Picard behaves when nobody is there to answer it.
    // Before changing one, check that the new version still names songs when run that way.
    private static readonly (string Version, string Hash) PicardRelease = SystemRunsPicard3
        ? ("3.0.6", "832f9990c97217571821ae5136c73b6aee77f0f8f44a1d4007d4d5ab34f6ecf7")
        : ("2.13.3", "ef3829555bf44a0a5a3e3849e0ae757782693b755e456340f51b36f5a28f732d");
    private static readonly string PicardName = $"MusicBrainz-Picard-{PicardRelease.Version}.exe";
    private static readonly string PicardUrl = $"https://github.com/metabrainz/picard/releases/download/release-{PicardRelease.Version}/{PicardName}";

    private readonly ResumableDownload _download = new(http, folder);
    private readonly SemaphoreSlim _gettingPicard = new(1);
    private readonly SemaphoreSlim _usingYtDlp = new(1);
    private bool _ytDlpChecked;

    private static readonly TimeSpan YtDlpCheckEvery = TimeSpan.FromHours(20);
    private static readonly TimeSpan DenoMaxAge = TimeSpan.FromDays(60);

    public string YtDlp => Path.Combine(folder, "yt-dlp", "yt-dlp.exe");
    public string Deno => Path.Combine(folder, "deno.exe");
    public string FfmpegFolder => Path.Combine(folder, "ffmpeg");
    public string Picard => Path.Combine(folder, "picard", PicardName);
    public string PicardSettings => Path.Combine(folder, "picard", "settings.ini");

    /// <summary>
    /// Where the window of this Picard takes songs. Picard makes the name from its version and from the
    /// BLAKE2b hash (16 bytes) of its settings file as given on the command line: "settings.ini".
    /// </summary>
    public static string PicardPipe => $"Picard_v{PicardRelease.Version.Replace('.', '-')}_187b655389d9db09141b7aa7c45b7354_pipe_file";

    private string CheckedStamp => Path.Combine(folder, "yt-dlp.sha256");

    /// <summary>
    /// Whether Picard 3 works here. It needs a file that Windows has had since version 10, but Wine and CrossOver,
    /// which run Windows programs on Mac and Linux, don't. Adding the file is not enough: Picard 3 then starts, but
    /// on the three Macs this was tried on it got no answers from the internet. Picard 2 did, and lacks no file.
    /// </summary>
    public static bool SystemRunsPicard3 => File.Exists(Path.Combine(Environment.SystemDirectory, "icuuc.dll"));

    private bool HasFfmpeg => File.Exists(Path.Combine(FfmpegFolder, "ffmpeg.exe"))
                           && File.Exists(Path.Combine(FfmpegFolder, "ffprobe.exe"));

    public bool Ready => File.Exists(YtDlp) && File.Exists(Deno) && HasFfmpeg;

    public async Task EnsureAsync(IProgress<string> status, CancellationToken ct)
    {
        await _usingYtDlp.WaitAsync(ct);
        try { await EnsureYtDlpAsync(status, ct); }
        finally { _usingYtDlp.Release(); }

        if (!HasFfmpeg) await InstallFfmpegAsync(status, ct);

        if (!File.Exists(Deno)) await InstallDenoAsync(status, ct);
        else if (IsOlderThan(Deno, DenoMaxAge))
            await TryRefresh(() => InstallDenoAsync(status, ct));
    }

    /// <summary>
    /// Runs yt-dlp for something else than a download, and fetches it first if needed. It is only updated when
    /// <see cref="EnsureAsync"/> hasn't done so yet, as there can be downloads after that, which are using it.
    /// </summary>
    public async Task<T> UseYtDlpAsync<T>(Func<Task<T>> use, IProgress<string> status, CancellationToken ct)
    {
        await _usingYtDlp.WaitAsync(ct);
        try
        {
            if (!_ytDlpChecked || !File.Exists(YtDlp)) await EnsureYtDlpAsync(status, ct);
            return await use();
        }
        finally { _usingYtDlp.Release(); }
    }

    private async Task EnsureYtDlpAsync(IProgress<string> status, CancellationToken ct)
    {
        if (!File.Exists(YtDlp)) await UpdateYtDlpAsync(status, ct);
        else if (IsOlderThan(CheckedStamp, YtDlpCheckEvery))
            await TryRefresh(() => UpdateYtDlpAsync(status, ct));
        _ytDlpChecked = true;
    }

    public async Task EnsurePicardAsync(IProgress<string> status, CancellationToken ct)
    {
        // Fixing songs and opening Picard's window can both ask for it at the same time.
        await _gettingPicard.WaitAsync(ct);
        try
        {
            if (File.Exists(Picard)) return;
            var temp = await _download.GetAsync(PicardUrl, PicardRelease.Hash, "Picard (first time only)", status, ct);
            var home = Directory.CreateDirectory(Path.GetDirectoryName(Picard)!);
            File.Move(temp, Picard, true);
            // What another version left behind, also its settings, because those of Picard 3 don't all suit Picard 2.
            foreach (var old in home.GetFiles().Where(file => file.Name != PicardName))
            {
                try { old.Delete(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // its window is open
            }
        }
        finally { _gettingPicard.Release(); }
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
            var zip = await _download.GetAsync(YtDlpBase + YtDlpZip, expected, "downloader", status, ct);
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
        var zip = await _download.GetAsync(FfmpegBase + FfmpegZip, expected, "MP3 converter", status, ct);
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
        var zip = await _download.GetAsync(DenoUrl, expected, "YouTube helper", status, ct);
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
}
