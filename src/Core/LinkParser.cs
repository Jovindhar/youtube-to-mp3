using System.Text.RegularExpressions;

namespace YouTubeToMp3.Core;

public enum LinkKind { Video, Playlist }

public sealed record YouTubeLink(LinkKind Kind, string Id)
{
    public string Url => Kind == LinkKind.Video
        ? $"https://www.youtube.com/watch?v={Id}"
        : $"https://www.youtube.com/playlist?list={Id}";
}

public sealed record ParseResult(IReadOnlyList<YouTubeLink> Links, int Duplicates, IReadOnlyList<string> Unrecognised);

/// <summary>Finds YouTube links in any pasted text and normalises them.</summary>
public static partial class LinkParser
{
    [GeneratedRegex(@"(?:https?://)?(?:[a-z0-9-]+\.)*(?:youtube\.com|youtube-nocookie\.com|youtu\.be)/[^\s<>""'|]+|https?://[^\s<>""'|]+",
        RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_-]{2,}$")]
    private static partial Regex PlaylistIdPattern();

    public static ParseResult Parse(string text)
    {
        var links = new List<YouTubeLink>();
        var seen = new HashSet<YouTubeLink>();
        var bad = new List<string>();
        var duplicates = 0;

        // Links pasted without a line break between them would otherwise be read as one.
        text = Regex.Replace(text, @"(?<=\S)(?=https?://)", " ", RegexOptions.IgnoreCase);

        foreach (Match match in UrlPattern().Matches(text))
        {
            var raw = match.Value.TrimEnd('.', ',', ';', ')', ']', '}', '!');
            var link = ParseOne(raw);
            if (link is null) bad.Add(raw);
            else if (seen.Add(link)) links.Add(link);
            else duplicates++;
        }
        return new ParseResult(links, duplicates, bad);
    }

    private static YouTubeLink? ParseOne(string raw)
    {
        if (!raw.Contains("://")) raw = "https://" + raw;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)) return null;

        var host = uri.Host.ToLowerInvariant();
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var query = ReadQuery(uri.Query);

        if (host == "youtu.be" || host.EndsWith(".youtu.be"))
            return Video(parts.FirstOrDefault());

        if (!IsHost(host, "youtube.com") && !IsHost(host, "youtube-nocookie.com")) return null;

        // A video opened from inside a playlist means that one video, not the whole list.
        if (query.TryGetValue("v", out var v) && Video(v) is { } video) return video;

        if (parts.Length >= 2 && parts[0].ToLowerInvariant() is "shorts" or "live" or "embed" or "v" && Video(parts.ElementAtOrDefault(1)) is { } byPath)
            return byPath;

        if (query.TryGetValue("list", out var list) && PlaylistIdPattern().IsMatch(list))
            return new YouTubeLink(LinkKind.Playlist, list);

        return null;
    }

    private static bool IsHost(string host, string domain) => host == domain || host.EndsWith("." + domain);

    private static YouTubeLink? Video(string? id) =>
        id is not null && VideoIdPattern().IsMatch(id) ? new YouTubeLink(LinkKind.Video, id) : null;

    private static Dictionary<string, string> ReadQuery(string query)
    {
        var result = new Dictionary<string, string>();
        foreach (var pair in query.TrimStart('?').Replace("&amp;", "&").Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq > 0) result.TryAdd(pair[..eq], Uri.UnescapeDataString(pair[(eq + 1)..]));
        }
        return result;
    }
}
