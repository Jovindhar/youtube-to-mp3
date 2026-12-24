using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace YouTubeToMp3.Core;

public sealed record DownloadUpdate(string? Title = null, double? Percent = null, bool Converting = false);

public sealed class DownloadException(string message, string detail) : Exception(message)
{
    public string Detail { get; } = detail;
}

public sealed record PlaylistEntry(string Id, string Title);

/// <summary>Runs yt-dlp to list playlists and turn one video into one MP3.</summary>
public sealed class Downloader(string ytDlp, string deno, string ffmpegFolder, string workFolder)
{
    private const string TagNoise =
        @"(?i)\s*[(\[][^)\]]*\b(?:official|lyrics?|visuali[sz]er|audio|music video|hd|hq|4k)\b[^)\]]*[)\]]";

    public async Task<IReadOnlyList<PlaylistEntry>> ListPlaylistAsync(string url, CancellationToken ct)
    {
        var entries = new List<PlaylistEntry>();
        await RunAsync(["--flat-playlist", "--print", "%(id)s\t%(title)s", url], line =>
        {
            var tab = line.IndexOf('\t');
            if (tab > 0) entries.Add(new PlaylistEntry(line[..tab], line[(tab + 1)..]));
        }, ct);
        return entries;
    }

    /// <summary>Downloads and converts one video, and returns the path of the finished MP3.</summary>
    public async Task<string> DownloadAsync(string url, string outputFolder, int bitrate, bool coverArt,
        IProgress<DownloadUpdate> progress, CancellationToken ct)
    {
        // Each video gets its own folder, so equal titles cannot collide and a cancel leaves nothing behind.
        var work = Path.Combine(workFolder, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        try
        {
            List<string> args =
            [
                "--no-playlist", "--format", "bestaudio/best",
                "--extract-audio", "--audio-format", "mp3", "--audio-quality", $"{bitrate}K",
                "--embed-metadata", "--no-embed-chapters",
                "--parse-metadata", "title:(?P<meta_artist>.+?) - (?P<meta_title>.+)",
                "--replace-in-metadata", "meta_title", TagNoise, "",
                "--windows-filenames", "--output", "%(title).120B.%(ext)s", "--paths", work,
                "--no-simulate", "--progress", "--newline",
                "--print", "before_dl:TITLE|%(title)s",
                "--progress-template", "download:PROG|%(progress._percent_str)s",
            ];
            if (coverArt) args.AddRange(["--embed-thumbnail", "--convert-thumbnails", "jpg"]);
            args.Add(url);

            await RunAsync(args, line =>
            {
                if (line.StartsWith("TITLE|")) progress.Report(new DownloadUpdate(Title: line[6..]));
                else if (line.StartsWith("PROG|") && double.TryParse(line[5..].Trim().TrimEnd('%'),
                             NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
                    progress.Report(new DownloadUpdate(Percent: percent, Converting: percent >= 100));
            }, ct);

            var mp3 = Directory.EnumerateFiles(work, "*.mp3").FirstOrDefault()
                      ?? throw new DownloadException("No MP3 was produced", "yt-dlp finished without creating an MP3 file.");
            return MoveToFreeName(mp3, outputFolder);
        }
        finally
        {
            await DeleteFolderAsync(work);
        }
    }

    public static string MoveToFreeName(string file, string folder)
    {
        Directory.CreateDirectory(folder);
        var name = Path.GetFileNameWithoutExtension(file);
        for (var n = 1; ; n++)
        {
            var target = Path.Combine(folder, n == 1 ? $"{name}.mp3" : $"{name} ({n}).mp3");
            if (File.Exists(target)) continue;
            try
            {
                File.Move(file, target);
                return target;
            }
            catch (IOException) when (File.Exists(target)) { } // another download took this name first
        }
    }

    private static async Task DeleteFolderAsync(string folder)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try { Directory.Delete(folder, true); return; }
            catch (DirectoryNotFoundException) { return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(300); }
        }
    }

    private async Task RunAsync(IEnumerable<string> args, Action<string> onLine, CancellationToken ct)
    {
        var start = new ProcessStartInfo(ytDlp)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in (string[])["--ignore-config", "--encoding", "utf-8", "--color", "never",
                     "--ffmpeg-location", ffmpegFolder, "--js-runtimes", "deno:" + deno])
            start.ArgumentList.Add(arg);
        foreach (var arg in args) start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new IOException("The downloader could not be started.");
        await using var kill = ct.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
        });

        var errors = new StringBuilder();
        var readErrors = Task.Run(async () =>
        {
            while (await process.StandardError.ReadLineAsync() is { } line)
                if (line.StartsWith("ERROR:")) errors.AppendLine(line);
        });
        while (await process.StandardOutput.ReadLineAsync() is { } line) onLine(line);
        await readErrors;
        await process.WaitForExitAsync();

        ct.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
        {
            var detail = errors.Length > 0 ? errors.ToString().Trim() : $"The downloader stopped with code {process.ExitCode}.";
            throw new DownloadException(Explain(detail), detail);
        }
    }

    /// <summary>Turns yt-dlp's error text into something a person can act on.</summary>
    public static string Explain(string error)
    {
        bool Has(string text) => error.Contains(text, StringComparison.OrdinalIgnoreCase);

        if (Has("not a bot") || Has("429")) return "YouTube is limiting downloads. Wait a while, then retry";
        if (Has("confirm your age")) return "Age-restricted, needs a YouTube sign-in";
        if (Has("members-only") || Has("members only") || Has("Join this channel")) return "Members-only video";
        if (Has("Private video") || Has("video is private")) return "Private video";
        if (Has("in your country") || Has("not made this video available")) return "Not available in your country";
        if (Has("live event will begin") || Has("Premieres in")) return "Not published yet";
        if (Has("unavailable") || Has("been removed") || Has("does not exist") || Has("terminated")) return "Video unavailable";
        if (Has("No space left")) return "The disk is full";
        if (Has("getaddrinfo") || Has("timed out") || Has("Unable to connect") || Has("Failed to resolve") || Has("Connection"))
            return "Connection problem. Check your internet, then retry";
        return "Failed. Double-click for details";
    }
}
