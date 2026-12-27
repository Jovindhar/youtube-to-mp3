namespace YouTubeToMp3.Core;

/// <summary>A video among the results of a search on YouTube.</summary>
public sealed record FoundVideo(string Id, string Title, string Channel, TimeSpan Length);

/// <summary>Finds the picture of a song's video on YouTube, for songs that have no album art.</summary>
/// <param name="search">Searches YouTube. The best results come first.</param>
public sealed class VideoPictures(Func<string, CancellationToken, Task<IReadOnlyList<FoundVideo>>> search, HttpClient http)
{
    // The largest first. Not every video has the first two, but all have the last.
    private static readonly string[] Sizes = ["maxresdefault", "hq720", "mqdefault"];

    /// <summary>Returns a JPEG, or null when the video isn't found or YouTube can't be reached.</summary>
    public async Task<byte[]?> FindAsync(SongTags song, string file, CancellationToken ct)
    {
        var (artist, title) = NameOf(song, file);
        try
        {
            var videos = await search($"{artist} {title}".Trim(), ct);
            return Choose(videos, artist, title, song.Length) is { } video ? await GetAsync(video.Id, ct) : null;
        }
        catch (Exception e) when (!ct.IsCancellationRequested
            && e is DownloadException or HttpRequestException or IOException or InvalidDataException or OperationCanceledException) { return null; }
    }

    /// <summary>What the song is called, going by its tags or else its file name. The artist can be missing.</summary>
    public static (string Artist, string Title) NameOf(SongTags song, string file)
    {
        if (song.Artist != "" && song.Title != "") return (song.Artist, SongNames.CleanTitle(song.Title));
        var name = Path.GetFileNameWithoutExtension(file);
        if (SongNames.FromFileName(name) is var (artist, title)) return (artist, SongNames.CleanTitle(title));
        return ("", SongNames.CleanTitle(song.Title != "" ? song.Title : SongNames.CleanFileName(name)));
    }

    /// <summary>Picks the video that is about this song, if any, as the picture of another one is worse than none.</summary>
    public static FoundVideo? Choose(IEnumerable<FoundVideo> videos, string artist, string title, TimeSpan length)
    {
        var titleKey = SongNames.Key(title);
        if (titleKey == "") return null;
        var artists = SongNames.ArtistKeys(artist);
        // A music video can have an intro, but an hour-long loop or a whole album is something else.
        // A title alone says little, so without an artist the length has to be right as well.
        var tolerance = TimeSpan.FromSeconds(artists.Count > 0 ? 90 : 3);

        return (from video in videos
                let words = SongNames.Key(video.Title)
                let difference = (video.Length - length).Duration()
                let isOwnChannel = artists.Any(SongNames.Key(video.Channel).Contains)
                where words.Contains(titleKey) && difference <= tolerance
                where artists.Count == 0 || isOwnChannel || artists.Any(words.Contains)
                // The artist's own videos have better pictures than those with lyrics, and "Adele - Topic" has the real cover.
                orderby !isOwnChannel, difference > TimeSpan.FromSeconds(10)
                select video).FirstOrDefault();
    }

    private async Task<byte[]?> GetAsync(string id, CancellationToken ct)
    {
        foreach (var size in Sizes)
        {
            using var answer = await http.GetAsync($"https://i.ytimg.com/vi/{id}/{size}.jpg", ct);
            if (answer.IsSuccessStatusCode) return await answer.Content.ReadAsByteArrayAsync(ct);
        }
        return null;
    }
}
