using Xunit;
using YouTubeToMp3.Core;

public class CoreTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=abc&t=10")]
    [InlineData("youtube.com/watch?feature=share&v=dQw4w9WgXcQ")]
    [InlineData("https://m.youtube.com/shorts/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/live/dQw4w9WgXcQ?feature=share")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://music.youtube.com/watch?v=dQw4w9WgXcQ&list=RDAMVM123")]
    [InlineData("1. My song (https://youtu.be/dQw4w9WgXcQ), nice")]
    public void Finds_video(string text)
    {
        var link = Assert.Single(LinkParser.Parse(text).Links);
        Assert.Equal(new YouTubeLink(LinkKind.Video, "dQw4w9WgXcQ"), link);
    }

    [Fact]
    public void Handles_bulk_text()
    {
        var result = LinkParser.Parse(
            "https://youtu.be/aaaaaaaaaaahttps://youtu.be/bbbbbbbbbbb\r\nhttps://www.youtube.com/watch?v=aaaaaaaaaaa, " +
            "https://www.youtube.com/playlist?list=PL123 https://example.com/x https://www.youtube.com/@channel");
        Assert.Equal(["aaaaaaaaaaa", "bbbbbbbbbbb", "PL123"], result.Links.Select(l => l.Id));
        Assert.Equal(LinkKind.Playlist, result.Links[2].Kind);
        Assert.Equal(1, result.Duplicates);
        Assert.Equal(2, result.Unrecognised.Count);
    }

    [Theory]
    [InlineData("https://notyoutube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com.evil.test/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/short")]
    public void Rejects_other_sites(string text) => Assert.Empty(LinkParser.Parse(text).Links);

    [Fact]
    public void Reads_all_three_checksum_formats()
    {
        var a = new string('a', 64);
        var b = new string('B', 64);
        Assert.Equal(a, ToolManager.FindHash($"{b}  yt-dlp\n{a}  yt-dlp.exe\n", "yt-dlp.exe"));
        Assert.Equal(b.ToLower(), ToolManager.FindHash($"\r\nAlgorithm : SHA256\r\nHash      : {b}\r\nPath : C:\\a.zip\r\n", null));
        Assert.Throws<InvalidDataException>(() => ToolManager.FindHash($"{a}  other", "yt-dlp.exe"));
    }

    [Fact]
    public void Picard_launches_stay_within_the_command_limit()
    {
        var files = Enumerable.Range(0, 500).Select(i => $@"C:\Music\{new string('x', 150)} {i}.mp3").ToList();
        var launches = Picard.BuildLaunches(files, true, new Version(3, 0));
        Assert.All(launches, l => Assert.True(l.Sum(a => a.Length + 3) < 32_000));
        Assert.All(launches, l => Assert.Equal(["-e", "SCAN"], l.TakeLast(2)));
        Assert.Equal(files, launches.SelectMany(l => l.Skip(2).SkipLast(2)));
    }

    [Theory]
    [InlineData("2.8")]
    [InlineData(null)]
    public void Older_picard_gets_plain_files(string? version) =>
        Assert.Equal(["a.mp3"], Picard.BuildLaunches(["a.mp3"], true, version is null ? null : new Version(version))[0]);

    [Fact]
    public void Same_title_does_not_overwrite()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var output = Path.Combine(root, "out");
        string Make() { var f = Path.Combine(root, "Song.mp3"); File.WriteAllText(f, ""); return f; }
        Assert.Equal("Song.mp3", Path.GetFileName(Downloader.MoveToFreeName(Make(), output)));
        Assert.Equal("Song (2).mp3", Path.GetFileName(Downloader.MoveToFreeName(Make(), output)));
        Directory.Delete(root, true);
    }
}
