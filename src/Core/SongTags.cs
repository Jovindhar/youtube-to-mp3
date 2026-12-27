namespace YouTubeToMp3.Core;

/// <summary>What a song's tags say about it.</summary>
/// <param name="ByPicard">True when Picard has filled in the tags from MusicBrainz.</param>
public sealed record SongTags(string Artist, string Title, TimeSpan Length, bool ByPicard, bool HasArt)
{
    /// <summary>Reads a song's tags, or returns null when the file is damaged or not really a song.</summary>
    public static SongTags? Read(string file)
    {
        try
        {
            using var song = TagLib.File.Create(file);
            var tag = song.Tag;
            // Older MP3 tags use "/" between artists, which would otherwise split a name such as AC/DC.
            return new SongTags(string.Join("/", tag.Performers), tag.Title ?? "", song.Properties?.Duration ?? TimeSpan.Zero,
                !string.IsNullOrEmpty(tag.MusicBrainzReleaseId) && !string.IsNullOrEmpty(tag.MusicBrainzArtistId), tag.Pictures.Length > 0);
        }
        catch (Exception e) when (IsUnusable(e)) { return null; }
    }

    /// <summary>Notes in the file which song it is, so that Picard fetches the rest.</summary>
    public static void Identify(string file, MusicBrainzMatch match)
    {
        try
        {
            using var song = TagLib.File.Create(file);
            song.Tag.MusicBrainzTrackId = match.RecordingId;
            song.Tag.MusicBrainzReleaseId = match.ReleaseId;
            song.Save();
        }
        catch (Exception e) when (IsUnusable(e)) { } // Picard then only has the sound to go by, as before
    }

    /// <summary>Adds a JPEG as the cover. Returns false when this kind of file can't hold one.</summary>
    public static bool AddCover(string file, byte[] picture)
    {
        try
        {
            using (var song = TagLib.File.Create(file))
            {
                song.Tag.Pictures = [new TagLib.Picture(picture) { Type = TagLib.PictureType.FrontCover, MimeType = "image/jpeg" }];
                song.Save();
            }
            return Read(file) is { HasArt: true };
        }
        catch (Exception e) when (IsUnusable(e)) { return false; }
    }

    private static bool IsUnusable(Exception e) => e is TagLib.CorruptFileException or TagLib.UnsupportedFormatException
        or IOException or UnauthorizedAccessException;
}
