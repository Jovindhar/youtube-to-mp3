// Looks real songs up by the kind of names that YouTube videos and downloaded files have.
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using YouTubeToMp3.Core;

(string Name, int Seconds)[] songs =
[
    ("Adele - Someone Like You (Official Music Video)", 285), ("The Weeknd - Blinding Lights (Official Video)", 262),
    ("Queen – Bohemian Rhapsody (Official Video Remastered)", 360), ("Michael Jackson - Billie Jean (Official Video)", 296),
    ("Mark Ronson - Uptown Funk (Official Video) ft. Bruno Mars", 271), ("Ed Sheeran - Shape of You (Official Music Video)", 264),
    ("Nirvana - Smells Like Teen Spirit (Official Music Video)", 279), ("Burna Boy - Last Last [Official Music Video]", 190),
    ("Rick Astley - Never Gonna Give You Up (Official Video) (4K Remaster)", 213), ("Coldplay - Yellow (Official Video)", 273),
    ("Davido - Fall (Official Video)", 240), ("Toto - Africa (Official HD Video)", 276), ("Yo Maps - So Mone (Official Music Video)", 230),
    ("Eminem - Lose Yourself [HD]", 326), ("Luis Fonsi - Despacito ft. Daddy Yankee", 282), ("Rema, Selena Gomez - Calm Down (Official Music Video)", 240),
    ("Wizkid - Essence (Official Video) ft. Tems", 248), ("Master KG - Jerusalema [Feat. Nomcebo] (Official Music Video)", 342),
    ("Beyoncé - Halo", 261), ("Guns N' Roses - Sweet Child O' Mine (Official Music Video)", 303), ("a-ha - Take On Me (Official Video) [4K]", 244),
    ("Shape of You - Ed Sheeran", 234), ("50 Cent - In Da Club (Official Music Video)", 249), ("01 - Adele - Hello", 295),
    ("Ed_Sheeran_-_Perfect_(Official_Music_Video)", 279), ("Simon & Garfunkel - The Sound of Silence (Audio)", 185),
    ("Elton John, Dua Lipa - Cold Heart (PNAU Remix) (Official Video)", 202), ("Kendrick Lamar - HUMBLE.", 177),
    ("Bob Marley & The Wailers - Is This Love (Official Music Video)", 232), ("Lucky Dube - Together As One", 250),
    ("AC/DC - Thunderstruck (Official Video)", 292), ("Tyla - Water (Official Music Video)", 200), ("Michael Jackson - Thriller (Official 4K Video)", 822),
    ("Whitney Houston - I Will Always Love You (Official 4K Video)", 275), ("Adele - Interview 2015", 600), ("My holiday - part 2", 60),
];
var part = int.Parse(args[0]); var parts = int.Parse(args[1]);
var http = new HttpClient(new Trace { InnerHandler = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All } });
http.DefaultRequestHeaders.UserAgent.ParseAdd("SongNamer/1.0");
var search = new MusicBrainzSearch(http);
for (var i = part; i < songs.Length; i += parts)
{
    var (name, seconds) = songs[i];
    var parsed = SongNames.FromFileName(name)!.Value;
    var clock = Stopwatch.StartNew();
    MusicBrainzMatch? match = null; string error = "";
    try
    {
        match = await search.FindAsync(parsed.Artist, parsed.Title, TimeSpan.FromSeconds(seconds), default)
             ?? await search.FindAsync(parsed.Title, parsed.Artist, TimeSpan.FromSeconds(seconds), default);
    }
    catch (Exception e) { error = e.GetType().Name + " " + e.Message + " " + e.InnerException?.Message; }
    var took = clock.ElapsedMilliseconds;
    var picked = match is null ? "NOTHING " + error : Trace.Describe(match);
    Console.WriteLine($"PICK {name}  =>  {picked}  ({took} ms, {Trace.Note})");
}

class Trace : DelegatingHandler
{
    static readonly List<JsonElement> Seen = [];
    public static string Note = "";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var response = await base.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (response.IsSuccessStatusCode)
        {
            var root = JsonDocument.Parse(text).RootElement;
            Seen.AddRange(root.GetProperty("recordings").EnumerateArray());
            Note = $"{root.GetProperty("count")} hits, {text.Length / 1000} kB";
        }
        else Note = "HTTP " + (int)response.StatusCode;
        response.Content = new StringContent(text, System.Text.Encoding.UTF8, "application/json");
        return response;
    }
    public static string Describe(MusicBrainzMatch match)
    {
        var recording = Seen.First(r => r.GetProperty("id").GetString() == match.RecordingId);
        var release = recording.GetProperty("releases").EnumerateArray().First(r => r.GetProperty("id").GetString() == match.ReleaseId);
        string Of(JsonElement e, string p) => e.TryGetProperty(p, out var v) ? v.ToString() : "-";
        var group = release.GetProperty("release-group");
        var credit = string.Concat(recording.GetProperty("artist-credit").EnumerateArray().Select(c => Of(c, "name") + (Of(c, "joinphrase") is "-" ? "" : Of(c, "joinphrase"))));
        return $"{credit} - {Of(recording, "title")} [{Of(recording, "disambiguation")}] on '{Of(release, "title")}' {Of(group, "primary-type")} {Of(group, "secondary-types")} {Of(release, "date")} {Of(release, "country")} {Of(release, "status")}";
    }
}
