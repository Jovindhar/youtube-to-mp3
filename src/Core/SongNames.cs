using System.Text;
using System.Text.RegularExpressions;

namespace YouTubeToMp3.Core;

/// <summary>Makes sense of the many ways in which the same artist and title get written.</summary>
public static partial class SongNames
{
    // These two are also given to yt-dlp, so they only use what .NET and Python have in common.

    /// <summary>
    /// "(Official Video)" and the like, but not "(Official Remix)", which is a different version of a song.
    /// Something must come before it, so a title is never emptied.
    /// </summary>
    public const string Noise =
        @"(?i)(?<=\S)\s*[(\[](?![^)\]]*\b(?:remix|live|acoustic|cover|instrumental|karaoke|slowed|sped)\b)" +
        @"[^)\]]*\b(?:offici[ae]l|oficial|lyrics?|visuali[sz]er|audio|video|m/?v|remaster(?:ed)?|hd|hq|4k)\b[^)\]]*[)\]]";

    /// <summary>"ft. Someone", with or without brackets.</summary>
    public const string Featuring =
        @"(?i)(?<=\S)\s+(?:[(\[](?:ft|feat|featuring)\b[^)\]]*[)\]]|(?:ft|feat|featuring)\b.*?(?=\s*[(\[]|$))";

    [GeneratedRegex($@"{Noise}|{Featuring}|(?<=\S)\s+\|.*$")]
    private static partial Regex Extras();

    // What converters and CD rippers put in file names: a website, a track number, a bit rate.
    [GeneratedRegex("""
        ^\W*(?:www\.)?[\w-]+\.(?:com|net|org|info|co|cc|io|to|me|guru|mobi)\b[\s\-–—:|\])]*
        | ^\d{1,3}(?:\s*[.)]\s* | \s-\s+(?=.+\s[-–—]\s))
        | [(\[]?\b(?:mp3\s*)?(?:128|160|192|256|320)\s*k(?:bps|b/s|b)?\b[)\]]?
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex FileNameJunk();

    [GeneratedRegex(@"\s+[-–—]\s+")]
    private static partial Regex Dash();

    [GeneratedRegex(@"\s*[,;/+]\s*|\s+(?:&|and|x|vs\.?|with|ft\.?|feat\.?|featuring)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex BetweenArtists();

    [GeneratedRegex(@"^the\s+(?=\S)", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingThe();

    /// <summary>Leaves only the title of something like "Hello (Official Video) ft. Someone | New 2024".</summary>
    public static string CleanTitle(string title) => Extras().Replace(title, "").Trim();

    /// <summary>Reads artist and title from a file name such as "01 - Adele - Hello (Official Video)".</summary>
    public static (string Artist, string Title)? FromFileName(string name)
    {
        return Dash().Split(CleanFileName(name), 2) is [{ Length: > 0 } artist, { Length: > 0 } title] ? (artist, title) : null;
    }

    /// <summary>Leaves out websites, track numbers and bit rates.</summary>
    public static string CleanFileName(string name)
    {
        // The junk can be stacked, as in "site.com - 01. Adele - Hello".
        name = name.Replace('_', ' ').Trim();
        for (var before = ""; before != name;) name = FileNameJunk().Replace(before = name, " ").Trim();
        return name;
    }

    /// <summary>What two spellings of the same name have in common: no case, accents, punctuation or "The".</summary>
    public static string Key(string name) => string.Concat(
        LeadingThe().Replace(name.Trim(), "").Replace("&", "and").Normalize(NormalizationForm.FormKD)
            .Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant));

    /// <summary>The keys of everyone in "Mark Ronson ft. Bruno Mars", and of the text as a whole.</summary>
    public static HashSet<string> ArtistKeys(string artist) =>
        BetweenArtists().Split(artist).Append(artist).Select(Key).Where(key => key != "").ToHashSet();
}
