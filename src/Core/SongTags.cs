namespace YouTubeToMp3.Core;

/// <summary>What a song's tags say about it.</summary>
public sealed record SongTags(string Artist, string Title, bool InMusicBrainz, bool HasArt)
{
    /// <summary>Reads a song's tags, or returns null when the file is damaged or not really a song.</summary>
    public static SongTags? Read(string file)
    {
        try
        {
            using var song = TagLib.File.Create(file);
            var tag = song.Tag;
            // Older MP3 tags use "/" between artists, which would otherwise split a name such as AC/DC.
            return new SongTags(string.Join("/", tag.Performers), tag.Title ?? "",
                !string.IsNullOrEmpty(tag.MusicBrainzReleaseId), tag.Pictures.Length > 0);
        }
        catch (Exception e) when (e is TagLib.CorruptFileException or TagLib.UnsupportedFormatException
                                      or IOException or UnauthorizedAccessException) { return null; }
    }
}
