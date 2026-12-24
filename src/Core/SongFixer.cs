using System.Diagnostics;

namespace YouTubeToMp3.Core;

/// <param name="Discard">Removes the old version once the fixed one is ready.</param>
public sealed record SongToFix(string File, Action<string> Discard);

public enum FixOutcome { Fixed, NotRecognised, Failed }

/// <param name="File">Where the song is now.</param>
public sealed record FixResult(FixOutcome Outcome, string File, bool HasArt = false, string? Error = null);

/// <summary>
/// Names songs, fills in their tags and adds album art by running MusicBrainz Picard out of sight.
/// Picard works on copies, because its changes cannot be undone and a run may be cancelled half-way.
/// </summary>
public sealed class SongFixer(string picard, string workFolder)
{
    // Songs are first recognised by their sound. Those that aren't are looked up by title and artist,
    // which is only trusted when both match closely. A popular song is on dozens of compilations, so
    // the release types steer Picard to the original album, whose cover people expect to see.
    private const string PicardSettings = """
        [persist]
        setup_wizard_completed=true
        tutorial_disabled=true

        [setting]
        show_new_user_dialog=false
        browser_integration=false
        match_min_similarity=0.85
        preferred_release_types=Album, Single, EP
        discouraged_release_types=Compilation, DJ-mix, Mixtape/Street, Live, Remix
        """;

    /// <summary>
    /// Fixes a batch of songs. A recognised song that is already in the output folder is replaced;
    /// one from anywhere else is left alone, and its fixed copy is saved to the output folder.
    /// </summary>
    public async Task<IReadOnlyList<FixResult>> FixAsync(IReadOnlyList<SongToFix> songs, string outputFolder, CancellationToken ct)
    {
        var work = Path.Combine(workFolder, "fix-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var results = new FixResult?[songs.Count];
            var copies = new Dictionary<int, string>();
            for (var i = 0; i < songs.Count; i++)
            {
                try { copies[i] = await CopyAsync(songs[i].File, Path.Combine(work, i.ToString()), ct); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    results[i] = new FixResult(FixOutcome.Failed, songs[i].File, Error: e.Message);
                }
            }

            var log = copies.Count > 0 ? await RunPicardAsync(copies.Values, work, ct) : "";

            foreach (var (i, copy) in copies)
            {
                var file = songs[i].File;
                try
                {
                    var tags = SongTags.Read(copy);
                    if (tags is { InMusicBrainz: true, Title: not "" })
                        results[i] = new FixResult(FixOutcome.Fixed, Place(copy, songs[i], outputFolder, tags), tags.HasArt);
                    else if (log.Contains($"Lookup network error for '{copy}'"))
                        results[i] = new FixResult(FixOutcome.Failed, file, Error: "MusicBrainz could not be reached.");
                    else
                        results[i] = new FixResult(FixOutcome.NotRecognised, file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    results[i] = new FixResult(FixOutcome.Failed, file, Error: e.Message);
                }
            }
            return results!;
        }
        finally
        {
            await SongFiles.DeleteFolderAsync(work);
        }
    }

    private static async Task<string> CopyAsync(string file, string folder, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        // Picard cannot open very long paths. The start of the name is kept because it can hint at the song.
        var name = Path.GetFileNameWithoutExtension(file);
        var copy = Path.Combine(folder, name[..Math.Min(name.Length, 80)].TrimEnd() + Path.GetExtension(file));
        await Task.Run(() => File.Copy(file, copy), ct);
        File.SetAttributes(copy, FileAttributes.Normal); // a read-only copy could not be saved
        return copy;
    }

    private static string Place(string copy, SongToFix song, string outputFolder, SongTags tags)
    {
        var name = SongFiles.NameFor(tags.Artist, tags.Title);
        if (!SongFiles.IsInside(song.File, outputFolder)) return SongFiles.MoveToFreeName(copy, outputFolder, name);

        // The fixed song is brought to the right drive before the old one goes, so a full disk loses nothing.
        var folder = Path.GetDirectoryName(song.File)!;
        var arrived = Path.Combine(folder, Guid.NewGuid().ToString("N") + Path.GetExtension(copy));
        try
        {
            File.Move(copy, arrived);
            song.Discard(song.File);
        }
        catch
        {
            File.Delete(arrived);
            throw;
        }
        return SongFiles.MoveToFreeName(arrived, folder, name);
    }

    /// <summary>Lets Picard identify and save the songs, and returns its log.</summary>
    private async Task<string> RunPicardAsync(IEnumerable<string> songs, string work, CancellationToken ct)
    {
        var settings = Path.Combine(work, "picard.ini");
        var log = Path.Combine(work, "picard.log");
        await File.WriteAllTextAsync(settings, PicardSettings, ct);

        var start = new ProcessStartInfo(picard) { UseShellExecute = false };
        start.Environment["QT_QPA_PLATFORM"] = "offscreen"; // no window
        start.Environment["TMP"] = start.Environment["TEMP"] = work; // so nothing is left behind when it is stopped
        foreach (var arg in Arguments(songs, settings, log)) start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new IOException("Picard could not be started.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(3) + TimeSpan.FromSeconds(30) * songs.Count());
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException e)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            ct.ThrowIfCancellationRequested();
            throw new IOException("Picard took too long to answer.", e);
        }
        if (process.ExitCode != 0) throw new IOException($"Picard stopped with code {process.ExitCode}.");
        return File.Exists(log) ? await File.ReadAllTextAsync(log, ct) : "";
    }

    private static List<string> Arguments(IEnumerable<string> songs, string settings, string log)
    {
        List<string> args = ["-c", settings, "--stand-alone-instance", "--no-player", "--no-restore", "--no-plugins", "--no-crash-dialog"];

        void Load(IEnumerable<string> files, params string[] then)
        {
            var list = files.ToList();
            if (list.Count > 0) args.AddRange(["-e", "LOAD", .. list, "-e", "SCAN", .. then]);
        }

        // Without a title and artist there is nothing reliable to look up, so those only go by sound.
        var described = songs.ToLookup(song => SongTags.Read(song) is { Artist: not "", Title: not "" });
        Load(described[true], "-e", "LOOKUP", "UNCLUSTERED");
        Load(described[false]);
        args.AddRange(["-e", "SAVE_MODIFIED", "-e", "WRITE_LOGS", log, "-e", "QUIT", "FORCE"]);
        return args;
    }
}
