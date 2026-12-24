namespace YouTubeToMp3.Core;

/// <summary>Builds the commands that hand MP3s to MusicBrainz Picard.</summary>
public static class Picard
{
    public const string DownloadPage = "https://picard.musicbrainz.org/downloads/";

    // Windows refuses command lines over 32,767 characters.
    private const int MaxCommandLength = 30_000;

    /// <summary>
    /// Returns the argument list for each launch. Picard 2.9 and later understand -e commands,
    /// so those can also be told to identify the songs by their sound (SCAN).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> BuildLaunches(IEnumerable<string> files, bool scan, Version? version)
    {
        var useScan = scan && version is not null && version >= new Version(2, 9);
        var launches = new List<IReadOnlyList<string>>();
        var batch = new List<string>();
        var length = 0;

        void Flush()
        {
            if (batch.Count == 0) return;
            launches.Add(useScan ? ["-e", "LOAD", .. batch, "-e", "SCAN"] : [.. batch]);
            batch.Clear();
            length = 0;
        }

        foreach (var file in files)
        {
            if (length + file.Length + 3 > MaxCommandLength) Flush();
            batch.Add(file);
            length += file.Length + 3;
        }
        Flush();
        return launches;
    }
}
