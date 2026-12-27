using System.Net;
using System.Security.Cryptography;
using System.Text;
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
    public void Picard_is_started_with_as_many_songs_as_fit()
    {
        var files = Enumerable.Range(0, 500).Select(i => $@"C:\Music\{new string('x', 150)} {i}.mp3").ToList();
        var (arguments, count) = Picard.FirstLaunch(files, true);
        Assert.True(arguments.Sum(a => a.Length + 3) < 32_000);
        Assert.InRange(count, 100, 499);
        Assert.Equal(["-e", "LOAD", .. files.Take(count), "-e", "SCAN"], arguments);
    }

    [Fact]
    public void Older_picard_gets_plain_files() =>
        Assert.Equal(["a.mp3"], Picard.FirstLaunch(["a.mp3"], false).Arguments);

    [Fact]
    public void Messages_to_picard_are_whole_and_within_its_limit()
    {
        var files = Enumerable.Range(0, 900).Select(i => $@"C:\Music\{new string('é', 60)} {i}.mp3").ToList();
        var messages = Picard.Messages(files).ToList();
        Assert.All(messages, m => Assert.InRange(m.Length, 1, 65_536));
        var commands = messages.SelectMany(m => Encoding.UTF8.GetString(m).Split('\0', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal([.. files.Select(f => "LOAD " + f), "SCAN"], commands);
    }

    [Theory]
    [InlineData("AC/DC", "T.N.T.", "AC-DC - T.N.T.")]
    [InlineData("Björk", "What's \"This\"? <live>", "Björk - What's 'This' live")]
    [InlineData("Prince", "1999: The Remix", "Prince - 1999 - The Remix")]
    [InlineData("", "Title only", "Title only")]
    public void Names_are_safe_for_windows(string artist, string title, string expected) =>
        Assert.Equal(expected, SongFiles.NameFor(artist, title));

    [Theory]
    [InlineData("Hello (Official Music Video)", "Hello")]
    [InlineData("Yellow [Official 4K Video] (Remastered 2020)", "Yellow")]
    [InlineData("Uptown Funk ft. Bruno Mars (Official Video)", "Uptown Funk")]
    [InlineData("Jerusalema [Feat. Nomcebo] (Official Music Video)", "Jerusalema")]
    [InlineData("Fall ft. Someone (Official Remix)", "Fall (Official Remix)")]
    [InlineData("Halo (Live) | New Year 2024", "Halo (Live)")]
    [InlineData("(Official Video)", "(Official Video)")]
    [InlineData("Left Outside Alone", "Left Outside Alone")]
    public void Titles_are_cleaned(string title, string expected) => Assert.Equal(expected, SongNames.CleanTitle(title));

    [Theory]
    [InlineData("Adele - Hello", "Adele", "Hello")]
    [InlineData("01 - Adele - Hello", "Adele", "Hello")]
    [InlineData("07. Adele – Hello", "Adele", "Hello")]
    [InlineData("Ed_Sheeran_-_Perfect_(MP3_160K)", "Ed Sheeran", "Perfect")]
    [InlineData("y2mate.com - 01. Adele - Hello 320kbps", "Adele", "Hello")]
    [InlineData("50 Cent - In Da Club", "50 Cent", "In Da Club")]
    [InlineData("311 - Amber", "311", "Amber")]
    [InlineData("a-ha - Take On Me", "a-ha", "Take On Me")]
    [InlineData("will.i.am - Scream & Shout", "will.i.am", "Scream & Shout")]
    [InlineData("holiday video 2", null, null)]
    public void File_names_are_understood(string name, string? artist, string? title) =>
        Assert.Equal(artist is null ? null : (artist, title!), SongNames.FromFileName(name));

    [Theory]
    [InlineData("The Weeknd", "weeknd")]
    [InlineData("Beyoncé", "BEYONCE")]
    [InlineData("Guns N’ Roses", "Guns N' Roses")]
    [InlineData("Simon & Garfunkel", "Simon and Garfunkel")]
    [InlineData("The The", "the")]
    public void Spellings_of_one_name_are_equal(string one, string other) => Assert.Equal(SongNames.Key(one), SongNames.Key(other));

    [Fact]
    public async Task Finds_the_original_album()
    {
        var search = Search("""
            {"recordings": [
              {"id": "hit-list", "score": 100, "title": "Shape of You", "length": 233712, "artist-credit": [{"name": "Ed Sheeran"}],
               "releases": [{"id": "hits", "title": "hits", "status": "Official", "date": "2017-02-01", "country": "GB", "release-group": {"primary-type": "Album", "secondary-types": ["Compilation"]}}]},
              {"id": "concert", "score": 99, "title": "Shape of You", "length": 233000, "disambiguation": "live, 2018", "artist-credit": [{"name": "Ed Sheeran"}],
               "releases": [{"id": "tour", "title": "tour", "status": "Official", "date": "2017-01-01", "country": "XW", "release-group": {"primary-type": "Album"}}]},
              {"id": "original", "score": 80, "title": "Shape of You", "length": 233712, "video": null, "artist-credit": [{"name": "Ed Sheeran"}],
               "releases": [
                 {"id": "single", "title": "Shape of You", "status": "Official", "date": "2017-01-06", "country": "XW", "release-group": {"primary-type": "Single"}},
                 {"id": "japan", "title": "japan", "status": "Official", "date": "2017-03-01", "country": "JP", "release-group": {"primary-type": "Album"}},
                 {"id": "album", "title": "album", "status": "Official", "date": "2017-03-03", "country": "XW", "release-group": {"primary-type": "Album"}},
                 {"id": "bootleg", "title": "bootleg", "status": "Bootleg", "date": "2016-01-01", "country": "XW", "release-group": {"primary-type": "Album"}},
                 {"id": "chart", "title": "chart", "status": "Official", "date": "2016-12-01", "country": "XW", "artist-credit": [{"name": "Various Artists"}], "release-group": {"primary-type": "Album"}},
                 {"id": "box", "title": "box", "status": "Official", "date": "2016-12-01", "country": "XW", "track-count": 900, "release-group": {"primary-type": "Album"}}]}]}
            """);
        Assert.Equal(new MusicBrainzMatch("original", "album"),
            await search.FindAsync("Ed Sheeran", "Shape of You (Official Video)", TimeSpan.FromSeconds(264), default));
    }

    [Fact]
    public async Task Prefers_the_single_that_is_named_after_the_song()
    {
        var search = Search("""
            {"recordings": [{"id": "song", "title": "Lose Yourself", "artist-credit": [{"name": "Eminem"}], "releases": [
              {"id": "b-side", "title": "Just Lose It", "status": "Official", "date": "2001", "release-group": {"primary-type": "Single"}},
              {"id": "own", "title": "Lose Yourself", "status": "Official", "date": "2002", "release-group": {"primary-type": "Single"}}]}]}
            """);
        Assert.Equal("own", (await search.FindAsync("Eminem", "Lose Yourself [HD]", TimeSpan.Zero, default))?.ReleaseId);
    }

    [Theory]
    [InlineData("Rema, Selena Gomez", "Calm Down", "duet")]
    [InlineData("Rema", "Calm Down (Official Video)", "solo")]
    [InlineData("Rema & Selena Gomez", "Calm Down (Remix)", null)]
    [InlineData("Remady", "Calm Down", null)]
    [InlineData("", "Calm Down", null)]
    public async Task Artist_and_title_must_both_be_right(string artist, string title, string? expected)
    {
        var search = Search("""
            {"recordings": [
              {"id": "solo", "title": "Calm Down", "length": 219000, "artist-credit": [{"name": "Rema"}],
               "releases": [{"id": "a", "title": "a", "status": "Official", "date": "2022", "release-group": {"primary-type": "Album"}}]},
              {"id": "duet", "title": "Calm Down", "length": 239000, "artist-credit": [{"name": "Rema", "joinphrase": " & "}, {"name": "Selena Gomez"}],
               "releases": [{"id": "b", "title": "b", "status": "Official", "date": "2023", "release-group": {"primary-type": "Album"}}]},
              {"id": "unreleased", "title": "Calm Down", "artist-credit": [{"name": "Rema"}]}]}
            """);
        Assert.Equal(expected, (await search.FindAsync(artist, title, TimeSpan.Zero, default))?.RecordingId);
    }

    [Fact]
    public async Task Asks_again_when_musicbrainz_is_busy()
    {
        const string song = """{"recordings": [{"id": "song", "title": "Hello", "artist-credit": [{"name": "Adele"}], "releases": [{"id": "25", "title": "25"}]}]}""";
        Assert.Equal("song", (await Search(song, timesBusy: 4).FindAsync("Adele", "Hello", TimeSpan.Zero, default))?.RecordingId);
        await Assert.ThrowsAsync<HttpRequestException>(() => Search(song, timesBusy: 5).FindAsync("Adele", "Hello", TimeSpan.Zero, default));
    }

    private static MusicBrainzSearch Search(string answer, int timesBusy = 0) =>
        new(new HttpClient(new Answer(answer, timesBusy))) { Pause = TimeSpan.Zero };

    private sealed class Answer(string json, int timesBusy) : HttpMessageHandler
    {
        private int _asked;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(_asked++ < timesBusy
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }

    [Fact]
    public async Task Songs_are_fixed_even_if_picard_crashes()
    {
        using var folder = new TempFolder();
        byte[] frame = [0xFF, 0xFB, 0x90, 0, .. new byte[413]];
        var song = folder.Write("song.mp3", [.. frame, .. frame, .. frame]);
        using (var file = TagLib.File.Create(song)) // as Picard would save it
        {
            file.Tag.Performers = ["Adele"];
            file.Tag.Title = "Hello";
            file.Tag.MusicBrainzArtistId = file.Tag.MusicBrainzReleaseId = "known";
            file.Save();
        }

        var results = new List<FixResult>();
        await new SongFixer(CrashingPicard(folder), folder.At("work"), Search("{}"), (_, _, _) => Task.FromResult<byte[]?>(null))
            .FixAsync([new SongToFix(song, File.Delete)], folder.At("out"), (_, result) => results.Add(result), default);
        Assert.Equal([new FixResult(FixOutcome.Fixed, folder.At("out/Adele - Hello.mp3"))], results);
    }

    [Fact]
    public async Task Unknown_songs_get_the_picture_of_their_video()
    {
        using var folder = new TempFolder();
        byte[] frame = [0xFF, 0xFB, 0x90, 0, .. new byte[413]];
        byte[] sound = [.. frame, .. frame, .. frame];
        var elsewhere = folder.Write("in/My band - Our song.mp3", sound);
        var inside = folder.Write("out/Other.mp3", sound);
        var withArt = folder.Write("in/With art.mp3", sound);
        Assert.True(SongTags.AddCover(withArt, [1]));
        var searched = new List<string>();

        var results = new Dictionary<int, FixResult>();
        await new SongFixer(CrashingPicard(folder), folder.At("work"), Search("{}"), (_, file, _) =>
            {
                searched.Add(file);
                return Task.FromResult<byte[]?>([0xFF, 0xD8, 7]);
            })
            .FixAsync([.. new[] { elsewhere, inside, withArt }.Select(file => new SongToFix(file, File.Delete))],
                folder.At("out"), results.Add, default);

        FixResult WithPicture(string file) => new(FixOutcome.NotRecognised, file, HasArt: true, HasNewArt: true);
        Assert.Equal(WithPicture(folder.At("out/My band - Our song.mp3")), results[0]);
        Assert.Equal(WithPicture(inside), results[1]);
        Assert.Equal(new FixResult(FixOutcome.NotRecognised, withArt), results[2]);
        Assert.Equal([elsewhere, inside], searched);
        Assert.Equal(sound, File.ReadAllBytes(elsewhere)); // the original stays as it was
        using var saved = TagLib.File.Create(inside);
        Assert.Equal([0xFF, 0xD8, 7], saved.Tag.Pictures.Single().Data.Data);
        Assert.Equal(2, Directory.GetFiles(folder.At("out")).Length);
    }

    [Theory]
    [InlineData("My Band", "Our Song (Official Video)", 200, "official")] // not the lyrics, even if their length is right
    [InlineData("Our song", "My band", 200, "lyrics")] // some files have it the wrong way round
    [InlineData("My band", "Our song", 261, "audio")] // rather the one with the same length
    [InlineData("Somebody", "Our song", 200, null)]
    [InlineData("", "Our song", 260, "audio")]
    [InlineData("", "Our song", 220, null)] // a title alone isn't enough
    [InlineData("My band", "Another song", 200, null)]
    public void Only_the_video_of_the_same_song_will_do(string artist, string title, int seconds, string? expected)
    {
        FoundVideo[] videos =
        [
            new("lyrics", "My Band - Our Song (Lyrics)", "7clouds", TimeSpan.FromSeconds(200)),
            new("loop", "My Band - Our Song [1 hour]", "Loops", TimeSpan.FromHours(1)),
            new("official", "My Band - Our Song (Official Video)", "MyBandVEVO", TimeSpan.FromSeconds(230)),
            new("audio", "Our Song", "My Band - Topic", TimeSpan.FromSeconds(260)),
        ];
        Assert.Equal(expected, VideoPictures.Choose(videos, artist, SongNames.CleanTitle(title), TimeSpan.FromSeconds(seconds))?.Id);
    }

    [Theory]
    [InlineData("Adele", "Hello (Official Video)", "x.mp3", "Adele", "Hello")]
    [InlineData("", "", "01 - Adele - Hello [HD].mp3", "Adele", "Hello")]
    [InlineData("", "", "07. Our_song 320kbps.mp3", "", "Our song")]
    [InlineData("", "Our song", "track 7.mp3", "", "Our song")]
    public void Songs_are_searched_by_tags_or_else_file_name(string artist, string title, string file, string expectedArtist, string expectedTitle) =>
        Assert.Equal((expectedArtist, expectedTitle), VideoPictures.NameOf(new SongTags(artist, title, TimeSpan.Zero, false, false), file));

    [Fact]
    public async Task Without_youtube_there_is_no_picture()
    {
        var song = new SongTags("My band", "Our song", TimeSpan.FromSeconds(230), false, false);
        IReadOnlyList<FoundVideo> found = [new("id", "My band - Our song", "", song.Length)];
        var offline = new VideoPictures((_, _) => throw new DownloadException("offline", ""), new HttpClient());
        Assert.Null(await offline.FindAsync(song, "x.mp3", default));
        var pictures = new VideoPictures((_, _) => Task.FromResult(found), new HttpClient(new Answer("jpeg", timesBusy: 2)));
        Assert.Equal("jpeg"u8.ToArray(), await pictures.FindAsync(song, "x.mp3", default)); // the third size
    }

    /// <summary>Crashes at once the first time, and the second time after it has written its log.</summary>
    private static string CrashingPicard(TempFolder folder)
    {
        if (OperatingSystem.IsWindows())
            return folder.Write("picard.cmd", Encoding.ASCII.GetBytes("""
                @if not exist "%~f0.ran" (type nul > "%~f0.ran" & exit /b 5)
                :next
                @if not "%~1"=="WRITE_LOGS" (shift & goto next)
                @type nul > "%~2"
                @exit /b 5
                """.ReplaceLineEndings("\r\n")));

        var script = folder.Write("picard", Encoding.ASCII.GetBytes("""
            #!/bin/sh
            [ -e "$0.ran" ] || { touch "$0.ran"; exit 5; }
            while [ "$1" != WRITE_LOGS ]; do shift; done
            touch "$2"
            exit 5
            """));
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return script;
    }

    [Fact]
    public void Finds_songs_in_files_and_folders()
    {
        using var folder = new TempFolder();
        foreach (var name in (string[])["a.MP3", "deep/er/b.flac", "notes.txt", "cover.jpg"]) folder.Write(name);
        var found = SongFiles.Find([folder.Path, folder.At("a.MP3"), folder.At("missing.mp3")]);
        Assert.Equal([folder.At("a.MP3"), folder.At("deep/er/b.flac")], found);
    }

    [Fact]
    public void Knows_which_songs_are_in_the_output_folder()
    {
        Assert.True(SongFiles.IsInside("/music/sub/a.mp3", "/music/"));
        Assert.False(SongFiles.IsInside("/music2/a.mp3", "/music"));
    }

    [Fact]
    public void Same_title_does_not_overwrite()
    {
        using var folder = new TempFolder();
        string Move() => Path.GetFileName(SongFiles.MoveToFreeName(folder.Write("x.flac"), folder.At("out"), "Song"));
        Assert.Equal("Song.flac", Move());
        Assert.Equal("Song (2).flac", Move());
    }

    [Fact]
    public async Task Download_continues_after_the_connection_drops()
    {
        using var folder = new TempFolder();
        var server = new DroppingServer(new byte[300_000], sendsBeforeDropping: 100_000);
        var file = await server.Download(folder).GetAsync("https://test/file.zip", server.Hash, "test", new Progress<string>(), default);
        Assert.Equal(server.Content, File.ReadAllBytes(file));
        Assert.Equal([null, 100_000, 200_000], server.StartedAt);
    }

    [Fact]
    public async Task Download_continues_after_the_app_was_closed()
    {
        using var folder = new TempFolder();
        var server = new DroppingServer(new byte[300_000], sendsBeforeDropping: int.MaxValue);
        folder.Write($"file.zip-{server.Hash[..12]}.part", new byte[250_000]);
        folder.Write("file.zip-older.part");
        await server.Download(folder).GetAsync("https://test/file.zip", server.Hash, "test", new Progress<string>(), default);
        Assert.Equal([250_000], server.StartedAt);
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task First_download_makes_its_folder()
    {
        using var folder = new TempFolder();
        var server = new DroppingServer(new byte[1000], sendsBeforeDropping: int.MaxValue);
        var download = new ResumableDownload(new HttpClient(server), folder.At("tools"));
        Assert.True(File.Exists(await download.GetAsync("https://test/file.zip", server.Hash, "test", new Progress<string>(), default)));
    }

    [Fact]
    public async Task Damaged_download_is_refused()
    {
        using var folder = new TempFolder();
        var server = new DroppingServer(new byte[1000], sendsBeforeDropping: int.MaxValue);
        await Assert.ThrowsAsync<InvalidDataException>(() => server.Download(folder)
            .GetAsync("https://test/file.zip", new string('a', 64), "test", new Progress<string>(), default));
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public string At(string name) => System.IO.Path.GetFullPath(name, Path);

        public string Write(string name, byte[]? content = null)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(At(name))!);
            File.WriteAllBytes(At(name), content ?? []);
            return At(name);
        }

        public void Dispose() => Directory.Delete(Path, true);
    }

    /// <summary>Serves a file but breaks the connection after a number of bytes.</summary>
    private sealed class DroppingServer(byte[] content, int sendsBeforeDropping) : HttpMessageHandler
    {
        public byte[] Content => content;
        public string Hash => Convert.ToHexStringLower(SHA256.HashData(content));
        public List<long?> StartedAt { get; } = [];

        public ResumableDownload Download(TempFolder folder) => new(new HttpClient(this), folder.Path) { RetryDelay = TimeSpan.Zero };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var from = request.Headers.Range?.Ranges.Single().From;
            StartedAt.Add(from);
            var rest = content[(int)(from ?? 0)..];
            var body = new StreamContent(new DroppingStream(rest, sendsBeforeDropping));
            body.Headers.ContentLength = rest.Length;
            return Task.FromResult(new HttpResponseMessage(from is null ? HttpStatusCode.OK : HttpStatusCode.PartialContent) { Content = body });
        }
    }

    private sealed class DroppingStream(byte[] content, int limit) : MemoryStream(content)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (Position >= limit && Position < Length) throw new IOException("connection reset");
            return base.ReadAsync(buffer[..(int)Math.Min(buffer.Length, limit - Position)], ct);
        }
    }
}
