using YouTubeToMp3.Core;
var d = new Downloader(args[0], "/none/deno", "/none", "/tmp/w");
var http = new HttpClient();
foreach (var (artist, title, file, s) in new (string, string, string, int)[] {
    ("Adele", "Hello", "a.mp3", 295), ("", "", "01 - Coldplay - Yellow.mp3", 269), ("", "", "Burna Boy - Last Last (Official Video).mp3", 172),
    ("Yo Maps", "Finally", "a.mp3", 230), ("", "", "Chef 187 - Nobody.mp3", 240), ("Toto", "Africa", "a.mp3", 295), ("", "", "track07.mp3", 200),
    ("", "", "holiday video 2.mp3", 60), ("", "", "Charlie bit my finger.mp3", 56), ("", "", "jawed - Me at the zoo.mp3", 19), ("Nobody Real", "Zxqv unknown", "a.mp3", 100), ("", "", "Take On Me - a-ha.mp3", 225) })
{
    var clock = System.Diagnostics.Stopwatch.StartNew(); var found = "";
    var p = new VideoPictures(async (q, ct) => { try { var r = await d.SearchAsync(q, ct);
        foreach (var v in r) found += $"\n      {v.Id} {v.Length} {v.Channel} | {v.Title}";
        var song = new SongTags(artist, title, TimeSpan.FromSeconds(s), false, false); var n = VideoPictures.NameOf(song, file);
        found = $"\n   chose {VideoPictures.Choose(r, n.Artist, n.Title, song.Length)?.Id}" + found; return r; } catch (DownloadException e) { found += e.Detail; throw; } }, http);
    var pic = await p.FindAsync(new SongTags(artist, title, TimeSpan.FromSeconds(s), false, false), file, default);
    Console.WriteLine($"PIC {artist}/{title}/{file} {s}s => {pic?.Length} bytes, starts {(pic is null ? "" : Convert.ToHexString(pic[..3]))} {clock.ElapsedMilliseconds} ms{found}");
}
