# YouTube to MP3 (Windows and Android)

Paste YouTube links in bulk and save them as MP3s, named properly and with album art. It can also
fix the names and album art of music you already have.

**Download** from [the latest release](../../releases/latest):

- Windows: `YouTubeToMP3.exe`
- Android 10 or newer: `YouTubeToMP3.apk`. If the phone says that the app isn't compatible, get
  `YouTubeToMP3-older-phones.apk`.

**On a Mac:** there is no Mac version, but the app also runs in
[CrossOver](https://www.codeweavers.com/crossover).

**Update:** every change to `main` is tested and built automatically, and a new release with the apps
appears a few minutes later. New versions install over the old one.

## Names and album art

The app runs [MusicBrainz Picard](https://picard.musicbrainz.org) in the background to recognise songs
by their sound, or else by an exact match on artist and title. It then saves them as
`Artist - Title` with full tags and album art.

- Songs you add from elsewhere are not changed: the fixed copy goes to the "Save to" folder.
- Songs already in the "Save to" folder are fixed there, and the old version goes to the Recycle Bin.
- Songs that are not recognised keep their name. "Open in Picard" lets you fix those by hand.
- Songs without album art get the picture of their video instead. For music that wasn't downloaded with the
  app, it looks for the video on YouTube, and only takes one with the same title, artist and about the same length.

## The Android app

Open the APK on the phone, and allow your browser or file app to install apps when Android asks.
Paste links, or use "Share" in the YouTube app. Songs are saved in `Music/YouTube to MP3`, where every
music app finds them, and downloads continue while you use other apps.

Picard doesn't exist for Android, so songs are only looked up by artist and title, not by their sound.
The app can't fix music that was already on the phone.

## For developers

- `src/Core`: link parsing, helper programs, downloading, and naming songs
- `src/App`: the WinForms window
- `tests`: unit tests
- `android`: the Android app, in Kotlin. Its search for songs is a port of the one in `src/Core`

Needs the .NET 10 SDK (Windows or Linux):

    dotnet test tests
    dotnet publish src/App -c Release -o publish

The app downloads yt-dlp, FFmpeg, Deno and Picard from their GitHub releases into
`%LOCALAPPDATA%\YouTubeToMP3` when they are first needed, and checks each against its SHA-256.

The Android app needs JDK 17 or newer and the Android SDK:

    cd android
    ./gradlew testDebugUnitTest assembleDebug
    ./gradlew connectedDebugAndroidTest   # with a phone or emulator

It contains Python and FFmpeg, and keeps yt-dlp up to date by itself. Releases are signed with the
secrets `ANDROID_KEYSTORE` (a PKCS12 file in base64, with the key `app`) and `ANDROID_KEYSTORE_PASSWORD`,
which are in the GitHub environment that is also called `ANDROID_KEYSTORE_PASSWORD`.
Without those, a release only holds the .exe.
