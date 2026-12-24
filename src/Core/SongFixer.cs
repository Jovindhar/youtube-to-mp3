using System.Diagnostics;
using System.Text.RegularExpressions;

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
public sealed partial class SongFixer(string picard, string workFolder, MusicBrainzSearch search)
{
    // The release types and countries steer Picard to the original album in its usual edition, because
    // a popular song is also on dozens of compilations.
    private const string PicardSettings = Picard.NoIntroduction + """
        browser_integration=false
        preferred_release_types=Album, Single, EP
        discouraged_release_types=Compilation, DJ-mix, Mixtape/Street, Live, Remix
        preferred_release_countries=XW, US, GB, XE
        network_transfer_timeout_seconds=60
        """;

    // MusicBrainz is regularly too busy for a moment, so songs that suffered from it get another chance.
    private const int MaxRounds = 3;
    private const string Unreachable = "MusicBrainz, where names and album art come from, is too busy or can't be reached. " +
        "Try again in a few minutes.";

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

            var undecided = await IdentifyAsync(copies, songs, work, ct);

            foreach (var (i, copy) in copies)
            {
                var file = songs[i].File;
                try
                {
                    results[i] = SongTags.Read(copy) is { ByPicard: true, Title: not "" } tags
                        ? new FixResult(FixOutcome.Fixed, Place(copy, songs[i], outputFolder, tags), tags.HasArt)
                        : undecided.Contains(i) ? new FixResult(FixOutcome.Failed, file, Error: Unreachable)
                        : new FixResult(FixOutcome.NotRecognised, file);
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

    /// <summary>Has Picard fill in the tags of every song it can. Returns those it could not finish because of the network.</summary>
    private async Task<List<int>> IdentifyAsync(Dictionary<int, string> copies, IReadOnlyList<SongToFix> songs, string work, CancellationToken ct)
    {
        var undecided = copies.Keys.ToList();
        var foundByName = new HashSet<int>();
        for (var round = 1; round <= MaxRounds && undecided.Count > 0; round++)
        {
            // Picard goes by the sound of a song, or by what was found by name in an earlier round.
            var undisturbed = await RunPicardAsync(undecided.Select(i => copies[i]), work, ct);
            undecided.RemoveAll(i => SongTags.Read(copies[i]) switch
            {
                null => true, // damaged, or not a song
                { ByPicard: true, HasArt: true } => true,
                { ByPicard: false } when !foundByName.Contains(i) => false,
                _ => undisturbed,
            });

            // A music video often sounds different from the album version, so what is left is looked up by name.
            foreach (var i in undecided.Except(foundByName).ToList())
            {
                if (SongTags.Read(copies[i]) is not { ByPicard: false } tags) continue;
                try
                {
                    if (await FindByNameAsync(tags, songs[i].File, ct) is { } match && SongTags.Identify(copies[i], match)) foundByName.Add(i);
                    else if (undisturbed) undecided.Remove(i);
                }
                catch (HttpRequestException) { break; } // it won't answer for the other songs either
            }
        }
        return undecided;
    }

    private async Task<MusicBrainzMatch?> FindByNameAsync(SongTags tags, string file, CancellationToken ct)
    {
        List<(string Artist, string Title)> names = [(tags.Artist, tags.Title)];
        // Existing music often has no tags, or "Title - Artist" as its name.
        if (SongNames.FromFileName(Path.GetFileNameWithoutExtension(file)) is var (first, second)) names.AddRange([(first, second), (second, first)]);
        foreach (var (artist, title) in names.Distinct())
            if (await search.FindAsync(artist, title, tags.Length, ct) is { } match) return match;
        return null;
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

    [GeneratedRegex(@"Network request error for .* code (?:0|429|5\d\d)\)")]
    private static partial Regex NetworkTrouble();

    /// <summary>Lets Picard identify and save the songs. Returns false when it had trouble with the network.</summary>
    private async Task<bool> RunPicardAsync(IEnumerable<string> songs, string work, CancellationToken ct)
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
        return !NetworkTrouble().IsMatch(await File.ReadAllTextAsync(log, ct));
    }

    private static List<string> Arguments(IEnumerable<string> songs, string settings, string log) =>
    [
        "-c", settings, "--stand-alone-instance", "--no-player", "--no-restore", "--no-plugins", "--no-crash-dialog",
        "-e", "LOAD", .. songs, "-e", "SCAN", "-e", "SAVE_MODIFIED", "-e", "WRITE_LOGS", log, "-e", "QUIT", "FORCE",
    ];
}
