# YouTube to MP3 (Windows)

Paste YouTube links in bulk and save them as MP3s, named properly and with album art. It can also
fix the names and album art of music you already have.

**Download:** open [the latest release](../../releases/latest) and get `YouTubeToMP3.exe`.

**On a Mac:** there is no Mac version, but the app also runs in
[CrossOver](https://www.codeweavers.com/crossover).

**Update:** every change to `main` is tested and built automatically, and a new release with the .exe
appears a few minutes later.

## Names and album art

The app runs [MusicBrainz Picard](https://picard.musicbrainz.org) in the background to recognise songs
by their sound, or else by an exact match on artist and title. It then saves them as
`Artist - Title` with full tags and album art.

- Songs you add from elsewhere are not changed: the fixed copy goes to the "Save to" folder.
- Songs already in the "Save to" folder are fixed there, and the old version goes to the Recycle Bin.
- Songs that are not recognised keep their name. "Open in Picard" lets you fix those by hand.

## For developers

- `src/Core`: link parsing, helper programs, downloading, and naming songs
- `src/Core/Wine`: a stand-in for a Windows file that Picard needs and CrossOver doesn't have
- `src/App`: the WinForms window
- `tests`: unit tests

Needs the .NET 10 SDK (Windows or Linux):

    dotnet test tests
    dotnet publish src/App -c Release -o publish

The app downloads yt-dlp, FFmpeg, Deno and Picard from their GitHub releases into
`%LOCALAPPDATA%\YouTubeToMP3` when they are first needed, and checks each against its SHA-256.
