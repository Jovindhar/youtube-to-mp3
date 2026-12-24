using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace YouTubeToMp3.Core;

/// <summary>A song on MusicBrainz, and the album or single to file it under.</summary>
public sealed record MusicBrainzMatch(string RecordingId, string ReleaseId);

/// <summary>
/// Finds songs on MusicBrainz by artist and title. Picard can do this too, but a popular song is on dozens
/// of compilations and Picard regularly picks one of those, or finds nothing at all.
/// </summary>
public sealed partial class MusicBrainzSearch(HttpClient http)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.KebabCaseLower };

    /// <summary>MusicBrainz allows one request per second.</summary>
    public TimeSpan Pause { get; init; } = TimeSpan.FromSeconds(1.1);

    /// <summary>Its answers are large, so they are asked for in compressed form.</summary>
    public static MusicBrainzSearch Online()
    {
        var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SongNamer/1.0");
        return new MusicBrainzSearch(http);
    }

    /// <summary>Returns the song only when both artist and title are the same, as a wrong name is worse than none.</summary>
    public async Task<MusicBrainzMatch?> FindAsync(string artist, string title, TimeSpan length, CancellationToken ct)
    {
        title = SongNames.CleanTitle(title);
        var titleKey = SongNames.Key(title);
        var artists = SongNames.ArtistKeys(artist);
        if (titleKey == "" || artists.Count == 0) return null;

        var found = await SearchAsync(Query(artist, title, length), ct);
        return (from recording in found.Recordings ?? []
                where SongNames.Key(SongNames.CleanTitle(recording.Title)) == titleKey
                let credited = Credited(recording.ArtistCredit)
                where artists.Overlaps(credited)
                from release in recording.Releases ?? []
                orderby artists.Count(name => !credited.Contains(name)),
                        IsOtherVersion(recording),
                        release.Status is not (null or "Official"),
                        Kind(release, titleKey, artists),
                        !IsAboutAsLong(recording, length),
                        Year(release),
                        Region(release),
                        release.Date
                select new MusicBrainzMatch(recording.Id, release.Id)).FirstOrDefault();
    }

    private static string Query(string artist, string title, TimeSpan length)
    {
        // Songs of about the same length come first, because only the first hundred are returned.
        var from = Math.Max(0, (long)(length - Tolerance).TotalMilliseconds);
        var to = (long)(length + Tolerance).TotalMilliseconds;
        return $"+recording:\"{Plain(title)}\" +artist:({Plain(artist).ToLowerInvariant()}) +status:official dur:[{from} TO {to}]";
    }

    // Characters that mean something in a search are left out. Lower case keeps "and" and "or" ordinary words.
    private static string Plain(string text) => SearchSyntax().Replace(text, " ").Trim();

    [GeneratedRegex(@"[^\p{L}\p{M}\p{N}'’.]+")]
    private static partial Regex SearchSyntax();

    private async Task<SearchResult> SearchAsync(string query, CancellationToken ct)
    {
        var url = "https://musicbrainz.org/ws/2/recording?fmt=json&limit=100&query=" + Uri.EscapeDataString(query);
        for (var attempt = 1; ; attempt++)
        {
            await Task.Delay(Pause * attempt, ct);
            try { return await http.GetFromJsonAsync<SearchResult>(url, Json, ct) ?? new SearchResult(null); }
            // It is often too busy to answer, but only for a moment.
            catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or JsonException or OperationCanceledException)
            {
                if (attempt == MaxAttempts) throw new HttpRequestException("MusicBrainz could not be reached.", e);
            }
        }
    }

    private static HashSet<string> Credited(IReadOnlyList<Credit>? credits) =>
        [.. (credits ?? []).Select(c => SongNames.Key(c.Name)), SongNames.Key(string.Concat((credits ?? []).Select(c => c.Name + c.Joinphrase)))];

    [GeneratedRegex(@"\b(?:live|remix|acoustic|instrumental|karaoke|demo|cappella|cover|edit)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OtherVersion();

    private static bool IsOtherVersion(Recording recording) =>
        recording.Video == true || OtherVersion().IsMatch(recording.Disambiguation ?? "");

    // The original album has the cover people expect, then the song's own single. Compilations come last.
    private static int Kind(Release release, string titleKey, HashSet<string> artists)
    {
        if (release.TrackCount > 100 || release.ArtistCredit is { Count: > 0 } credits && !artists.Overlaps(Credited(credits))) return 5;
        return (release.ReleaseGroup?.PrimaryType, release.ReleaseGroup?.SecondaryTypes) switch
        {
            ("Album", null or []) => 0,
            ("Single", null or []) when SongNames.Key(release.Title) == titleKey => 1,
            ("EP", null or []) => 2,
            (_, ["Soundtrack"]) => 3,
            ("Single", null or []) => 4, // the other side of another song's single
            _ => 5,
        };
    }

    private static bool IsAboutAsLong(Recording recording, TimeSpan length) =>
        Math.Abs((recording.Length ?? 0) - length.TotalMilliseconds) <= Tolerance.TotalMilliseconds;

    private static string Year(Release release) => release.Date is { Length: >= 4 } date ? date[..4] : "9999";

    // Among editions of one album, a worldwide or English one has the title in its usual spelling.
    private static int Region(Release release) => release.Country is "XW" or "US" or "GB" or "XE" ? 0 : 1;

    private sealed record SearchResult(IReadOnlyList<Recording>? Recordings);
    private sealed record Recording(string Id, string Title, int? Length, bool? Video, string? Disambiguation,
        IReadOnlyList<Credit>? ArtistCredit, IReadOnlyList<Release>? Releases);
    private sealed record Credit(string Name, string? Joinphrase);
    private sealed record Release(string Id, string Title, string? Status, string? Date, string? Country, int? TrackCount,
        IReadOnlyList<Credit>? ArtistCredit, ReleaseGroup? ReleaseGroup);
    private sealed record ReleaseGroup(string? PrimaryType, IReadOnlyList<string>? SecondaryTypes);
}
