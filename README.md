# YouTube to MP3 (Windows)

Paste YouTube links in bulk and save them as MP3s, with optional hand-off to MusicBrainz Picard.

**Download:** open [the latest release](../../releases/latest) and get `YouTubeToMP3.exe`.

**Update:** every change to `main` is tested and built automatically, and a new release with the .exe
appears a few minutes later.

- `src/Core`: link parsing, helper-program setup, downloading, Picard commands
- `src/App`: the WinForms window
- `tests`: unit tests

Needs the .NET 10 SDK (Windows or Linux):

    dotnet test tests
    dotnet publish src/App -c Release -o publish

On first use the app downloads yt-dlp, FFmpeg and Deno from their GitHub releases into
`%LOCALAPPDATA%\YouTubeToMP3`, checking each against its published SHA-256.
