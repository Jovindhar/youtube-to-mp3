using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace YouTubeToMp3.Core;

/// <param name="Discard">Removes the old version once the fixed one is ready.</param>
public sealed record SongToFix(string File, Action<string> Discard);

public enum FixOutcome { Fixed, NotRecognised, Failed }

/// <param name="File">Where the song is now.</param>
/// <param name="HasNewArt">True when a song that was not recognised got the picture of its video.</param>
public sealed record FixResult(FixOutcome Outcome, string File, bool HasArt = false, string? Error = null, bool HasNewArt = false);

/// <summary>
/// Names songs, fills in their tags and adds album art by running MusicBrainz Picard out of sight.
/// Picard works on copies, because its changes cannot be undone and a run may be cancelled half-way.
/// </summary>
/// <param name="findPicture">Finds another picture for a song (given its tags and file) without album art, or returns null.</param>
public sealed partial class SongFixer(string picard, string workFolder, MusicBrainzSearch search,
    Func<SongTags, string, CancellationToken, Task<byte[]?>> findPicture)
{
    // The release types and countries steer Picard to the original album in its usual edition, because
    // a popular song is also on dozens of compilations.
    private static readonly string[] Preferred = ["Album", "Single", "EP"];
    private static readonly string[] Discouraged = ["Compilation", "DJ-mix", "Mixtape/Street", "Live", "Remix"];
    private static readonly string PicardSettings = Picard.NoIntroduction + $"""
        browser_integration=false
        preferred_release_types={string.Join(", ", Preferred)}
        discouraged_release_types={string.Join(", ", Discouraged)}
        release_type_scores={string.Join(", ", Preferred.Select((type, i) => Score(type, 1 - i / 6.0)).Concat(Discouraged.Select(type => Score(type, 0))))}
        preferred_release_countries=XW, US, GB, XE
        network_transfer_timeout_seconds=60
        """;

    /// <summary>
    /// Picard 2 wants a score for each release type, from 0 to 1, where Picard 3 has the two lists. This is how Qt
    /// writes such a pair in a settings file: a list (9) of 2 items, which are a text (10) and a number (6).
    /// </summary>
    private static string Score(string type, double score)
    {
        var text = Encoding.BigEndianUnicode.GetBytes(type);
        byte[] pair = [0, 0, 0, 9, 0, 0, 0, 2, 0, 0, 0, 10, 0, 0, 0, (byte)text.Length, .. text, 0, 0, 0, 6, .. BitConverter.GetBytes(score).Reverse()];
        return $"@Variant({string.Concat(pair.Select(b => $@"\x{b:x2}"))})";
    }

    // MusicBrainz is regularly too busy for a moment, so songs that suffered from it get another chance.
    private const int MaxRounds = 3;
    private const string Unreachable = "MusicBrainz, where names and album art come from, is too busy or can't be reached. " +
        "Try again in a few minutes.";

    /// <summary>A song that is being worked on.</summary>
    private sealed class Job(int index, SongToFix song, string copy)
    {
        public int Index => index;
        public SongToFix Song => song;
        public string Copy => copy;
        public bool SearchedByName { get; set; }
    }

    /// <summary>
    /// Fixes a batch of songs, and reports each by its index as soon as it is settled. A recognised song that
    /// is already in the output folder is replaced; one from anywhere else is left alone, and its fixed copy
    /// is saved to the output folder. The same goes for a song that is not recognised but gets a picture.
    /// </summary>
    public async Task FixAsync(IReadOnlyList<SongToFix> songs, string outputFolder, Action<int, FixResult> report, CancellationToken ct)
    {
        var work = Path.Combine(workFolder, "fix-" + Guid.NewGuid().ToString("N")[..8]);
        var open = new List<Job>();
        void Settle(Job job, FixResult result)
        {
            open.Remove(job);
            report(job.Index, result);
        }
        try
        {
            for (var i = 0; i < songs.Count; i++)
            {
                try { open.Add(new Job(i, songs[i], await CopyAsync(songs[i].File, Path.Combine(work, i.ToString()), ct))); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    report(i, new FixResult(FixOutcome.Failed, songs[i].File, Error: e.Message));
                }
            }

            string? trouble = null;
            for (var round = 1; round <= MaxRounds && open.Count > 0; round++)
            {
                // Picard goes by the sound of a song, or by what was found by name in an earlier round.
                trouble = await RunPicardAsync([.. open.Select(job => job.Copy)], work, ct);
                foreach (var job in open.ToList())
                {
                    var tags = SongTags.Read(job.Copy);
                    if (tags is { ByPicard: true })
                    {
                        if (tags.HasArt || trouble is null || round == MaxRounds) Settle(job, await SaveAsync(job, tags, outputFolder, ct));
                    }
                    else if (tags is null || job.SearchedByName && trouble is null) Settle(job, await NotRecognisedAsync(job, outputFolder, ct));
                }
                if (round == MaxRounds) break;

                // A music video often sounds different from the album version, so what is left is looked up by name.
                foreach (var job in open.Where(job => !job.SearchedByName).ToList())
                {
                    if (SongTags.Read(job.Copy) is not { ByPicard: false } tags) continue;
                    try
                    {
                        var match = await FindByNameAsync(tags, job.Song.File, ct);
                        job.SearchedByName = true;
                        if (match is not null) SongTags.Identify(job.Copy, match);
                        else if (trouble is null) Settle(job, await NotRecognisedAsync(job, outputFolder, ct));
                    }
                    catch (HttpRequestException) { break; } // it won't answer for the other songs either
                }
            }
            foreach (var job in open.ToList()) Settle(job, new FixResult(FixOutcome.Failed, job.Song.File, Error: trouble ?? Unreachable));
        }
        finally
        {
            await SongFiles.DeleteFolderAsync(work);
        }
    }

    private async Task<FixResult> NotRecognisedAsync(Job job, string outputFolder, CancellationToken ct)
    {
        var unchanged = new FixResult(FixOutcome.NotRecognised, job.Song.File);
        if (SongTags.Read(job.Copy) is not { HasArt: false } tags || await findPicture(tags, job.Song.File, ct) is not { } picture) return unchanged;
        try
        {
            // The copy can hold leftovers of the search for its name.
            await Task.Run(() => File.Copy(job.Song.File, job.Copy, true), ct);
            File.SetAttributes(job.Copy, FileAttributes.Normal);
            if (!SongTags.AddCover(job.Copy, picture)) return unchanged;
            var file = Place(job.Copy, job.Song, outputFolder, Path.GetFileNameWithoutExtension(job.Song.File));
            return unchanged with { File = file, HasArt = true, HasNewArt = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) 
        {
            return new FixResult(FixOutcome.Failed, job.Song.File, Error: e.Message);
        }
    }

    private async Task<FixResult> SaveAsync(Job job, SongTags tags, string outputFolder, CancellationToken ct)
    {
        if (tags.Title == "") return await NotRecognisedAsync(job, outputFolder, ct);
        var hasArt = tags.HasArt || await findPicture(tags, job.Song.File, ct) is { } picture && SongTags.AddCover(job.Copy, picture);
        try { return new FixResult(FixOutcome.Fixed, Place(job.Copy, job.Song, outputFolder, SongFiles.NameFor(tags.Artist, tags.Title)), hasArt); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new FixResult(FixOutcome.Failed, job.Song.File, Error: e.Message);
        }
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

    private static string Place(string copy, SongToFix song, string outputFolder, string name)
    {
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

    // Only what Picard gave up on. When a server is busy, it first tries again by itself.
    [GeneratedRegex("Lookup network error for|<Album .*>: ")]
    private static partial Regex NetworkTrouble();

    /// <summary>Lets Picard identify and save the songs. Returns what kept it from doing so, if another try may help.</summary>
    private async Task<string?> RunPicardAsync(IReadOnlyList<string> songs, string work, CancellationToken ct)
    {
        var settings = Path.Combine(work, "picard.ini");
        var log = Path.Combine(work, "picard.log");
        await File.WriteAllTextAsync(settings, PicardSettings, ct);
        File.Delete(log); // of an earlier round

        var start = new ProcessStartInfo(picard) { UseShellExecute = false };
        start.Environment["QT_QPA_PLATFORM"] = "offscreen"; // no window
        start.Environment["TMP"] = start.Environment["TEMP"] = work; // so nothing is left behind when it is stopped
        foreach (var arg in Arguments(songs, settings, log)) start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new IOException("Picard could not be started.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(3) + TimeSpan.FromSeconds(30) * songs.Count);
        await using var stop = process.StopOn(limit.Token);
        await process.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        // The log comes last, so the songs are saved once it is there, even if Picard then crashes while closing.
        if (File.Exists(log)) return NetworkTrouble().IsMatch(await File.ReadAllTextAsync(log, ct)) ? Unreachable : null;
        if (limit.IsCancellationRequested) throw new IOException("Picard took too long to answer.");
        return $"Picard, which finds names and album art, stopped unexpectedly (code {process.ExitCode}). Try again.";
    }

    private static List<string> Arguments(IEnumerable<string> songs, string settings, string log) =>
    [
        "-c", settings, "--stand-alone-instance", "--no-player", "--no-restore", "--no-plugins", "--no-crash-dialog",
        "-e", "LOAD", .. songs, "-e", "SCAN", "-e", "SAVE_MODIFIED", "-e", "WRITE_LOGS", log, "-e", "QUIT", "FORCE",
    ];
}
