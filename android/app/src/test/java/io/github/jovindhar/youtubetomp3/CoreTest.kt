package io.github.jovindhar.youtubetomp3

import com.mpatric.mp3agic.ID3v24Tag
import com.mpatric.mp3agic.Mp3File
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.io.FileNotFoundException
import java.io.IOException

/** The cases for links and names are those of the Windows app, so that both keep working alike. */
class CoreTest {
    @Test
    fun `finds a video in any kind of link`() {
        for (text in listOf(
            "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            "https://youtu.be/dQw4w9WgXcQ?si=abc&t=10",
            "youtube.com/watch?feature=share&v=dQw4w9WgXcQ",
            "https://m.youtube.com/shorts/dQw4w9WgXcQ",
            "https://www.youtube.com/live/dQw4w9WgXcQ?feature=share",
            "https://www.youtube.com/embed/dQw4w9WgXcQ",
            "https://music.youtube.com/watch?v=dQw4w9WgXcQ&list=RDAMVM123",
            "1. My song (https://youtu.be/dQw4w9WgXcQ), nice"))
            assertEquals(text, listOf(YouTubeLink("dQw4w9WgXcQ", false)), LinkParser.parse(text).links)
    }

    @Test
    fun `handles bulk text`() {
        val result = LinkParser.parse(
            "https://youtu.be/aaaaaaaaaaahttps://youtu.be/bbbbbbbbbbb\r\nhttps://www.youtube.com/watch?v=aaaaaaaaaaa, " +
                "https://www.youtube.com/playlist?list=PL123 https://example.com/x https://www.youtube.com/@channel")
        assertEquals(listOf("aaaaaaaaaaa", "bbbbbbbbbbb", "PL123"), result.links.map { it.id })
        assertTrue(result.links[2].isPlaylist)
        assertEquals(1, result.duplicates)
        assertEquals(2, result.unrecognised.size)
    }

    @Test
    fun `rejects other sites`() {
        for (text in listOf("https://notyoutube.com/watch?v=dQw4w9WgXcQ", "https://youtube.com.evil.test/watch?v=dQw4w9WgXcQ", "https://youtu.be/short"))
            assertEquals(text, emptyList<YouTubeLink>(), LinkParser.parse(text).links)
    }

    @Test
    fun `cleans titles`() {
        for ((title, expected) in listOf(
            "Hello (Official Music Video)" to "Hello",
            "Yellow [Official 4K Video] (Remastered 2020)" to "Yellow",
            "Uptown Funk ft. Bruno Mars (Official Video)" to "Uptown Funk",
            "Jerusalema [Feat. Nomcebo] (Official Music Video)" to "Jerusalema",
            "Fall ft. Someone (Official Remix)" to "Fall (Official Remix)",
            "Halo (Live) | New Year 2024" to "Halo (Live)",
            "(Official Video)" to "(Official Video)",
            "Left Outside Alone" to "Left Outside Alone"))
            assertEquals(expected, SongNames.cleanTitle(title))
    }

    @Test
    fun `sees that spellings of one name are equal`() {
        for ((one, other) in listOf("The Weeknd" to "weeknd", "Beyoncé" to "BEYONCE", "Guns N’ Roses" to "Guns N' Roses",
            "Simon & Garfunkel" to "Simon and Garfunkel", "The The" to "the"))
            assertEquals(SongNames.key(one), SongNames.key(other))
    }

    @Test
    fun `makes safe file names`() {
        assertEquals("AC-DC - T.N.T", SongNames.fileName("AC/DC", "T.N.T."))
        assertEquals("Björk - What's 'This' live", SongNames.fileName("Björk", "What's \"This\"? <live>"))
        assertEquals("Prince - 1999 - The Remix", SongNames.fileName("Prince", "1999: The Remix"))
        assertEquals("Title only", SongNames.fileName("", "Title only"))
        assertEquals("Song", SongNames.fileName("", "???"))
        assertTrue(SongNames.fileName("", "日".repeat(300)).toByteArray().size <= 230)
    }

    @Test
    fun `guesses the song from the video`() {
        val video = VideoInfo("Adele - Hello (Official Music Video)", "AdeleVEVO")
        assertEquals(listOf("Adele" to "Hello (Official Music Video)", "Hello (Official Music Video)" to "Adele"), Naming.guesses(video))
        assertEquals(Song("Adele", "Hello"), Naming.fromVideo(video))
        assertEquals(listOf("Adele" to "Hello"), Naming.guesses(VideoInfo("Hello", "Adele - Topic")))
        assertEquals(Song("Adele", "Hello"), Naming.fromVideo(VideoInfo("Whatever", "Label", "Adele", "Hello")))
    }

    @Test
    fun `reads what yt-dlp says about a video`() =
        assertEquals(VideoInfo("A \u00e9", "Chan", "", "", 61),
            Downloader.readInfo("""{"title": "A \u00e9", "channel": "Chan", "uploader": "Up", "artist": null, "duration": 61.4}"""))

    @Test
    fun `finds the original album`() = runBlocking {
        val song = search(SHAPE_OF_YOU).find("Ed Sheeran", "Shape of You (Official Video)", 264)
        assertEquals(Song("Ed Sheeran", "Shape of You", "÷", "Ed Sheeran", "2017", "4", "album", "group"), song)
    }

    @Test
    fun `artist and title must both be right`() = runBlocking {
        assertNull(search(SHAPE_OF_YOU).find("Ed Sheeranson", "Shape of You", 233))
        assertNull(search(SHAPE_OF_YOU).find("Ed Sheeran", "Shape of You (Remix)", 233))
        assertNull(search(SHAPE_OF_YOU).find("", "Shape of You", 233))
    }

    @Test
    fun `asks again while MusicBrainz is busy`() = runBlocking {
        var asked = 0
        val search = MusicBrainzSearch({ if (asked++ < 3) throw IOException("busy") else SHAPE_OF_YOU.toByteArray() }, 0)
        assertEquals("album", search.find("Ed Sheeran", "Shape of You", 233)?.releaseId)
        assertThrows(IOException::class.java) { runBlocking { MusicBrainzSearch({ throw IOException("busy") }, 0).find("A", "B", 1) } }
        Unit
    }

    @Test
    fun `takes the cover of another edition when there is none`() = runBlocking {
        val search = MusicBrainzSearch({ if ("release-group" in it) byteArrayOf(1) else throw FileNotFoundException() }, 0)
        assertArrayEquals(byteArrayOf(1), search.cover(Song("a", "b", releaseId = "r", releaseGroupId = "g")))
        assertNull(search.cover(Song("a", "b", releaseId = "r")))
    }

    @Test
    fun `takes the largest picture of a video`() {
        val asked = mutableListOf<String>()
        assertArrayEquals(byteArrayOf(1), VideoPicture.get("abc") { asked += it; if ("maxres" in it) throw FileNotFoundException() else byteArrayOf(1) })
        assertEquals(listOf("https://i.ytimg.com/vi/abc/maxresdefault.jpg", "https://i.ytimg.com/vi/abc/hq720.jpg"), asked)
        assertNull(VideoPicture.get("abc") { throw IOException("offline") })
    }

    @Test
    fun `replaces all tags`() {
        val frame = byteArrayOf(-1, -5, -112, 0) + ByteArray(413)
        val from = File.createTempFile("song", ".mp3").apply { writeBytes(frame + frame + frame + frame) }
        val to = File.createTempFile("tagged", ".mp3")
        val png = byteArrayOf(-119, 'P'.code.toByte(), 'N'.code.toByte(), 'G'.code.toByte(), 0)
        Tags.write(from, to, Song("Björk", "東京", "Album", "Various", "1999", "7"), png)
        val tag = Mp3File(to).id3v2Tag as ID3v24Tag
        assertEquals(listOf("Björk", "東京", "Album", "Various", "1999", "7", "image/png"),
            listOf(tag.artist, tag.title, tag.album, tag.albumArtist, tag.recordingTime, tag.track, tag.albumImageMimeType))
        assertArrayEquals(png, tag.albumImage)
        assertTrue("the sound is unchanged", to.readBytes().takeLast(from.length().toInt()) == from.readBytes().toList())
        Tags.write(to, from, Song("A", "B"), null)
        assertEquals("the old tag is gone", 4 * 417 + 10 + 2 * (10 + 1 + 1), from.length().toInt())
        assertNull(Mp3File(from).id3v2Tag.albumImage)
        assertNull(Mp3File(from).id3v2Tag.album)
    }

    private fun search(answer: String) = MusicBrainzSearch({ answer.toByteArray() }, 0)

    private companion object {
        const val SHAPE_OF_YOU = """
            {"recordings": [
              {"id": "hit-list", "title": "Shape of You", "length": 233712, "artist-credit": [{"name": "Ed Sheeran"}],
               "releases": [{"id": "hits", "title": "hits", "status": "Official", "date": "2017-02-01", "country": "GB", "release-group": {"primary-type": "Album", "secondary-types": ["Compilation"]}}]},
              {"id": "concert", "title": "Shape of You", "length": 233000, "disambiguation": "live, 2018", "artist-credit": [{"name": "Ed Sheeran"}],
               "releases": [{"id": "tour", "title": "tour", "status": "Official", "date": "2017-01-01", "country": "XW", "release-group": {"primary-type": "Album"}}]},
              {"id": "original", "title": "Shape of You", "length": 233712, "video": null, "artist-credit": [{"name": "Ed Sheeran"}],
               "releases": [
                 {"id": "single", "title": "Shape of You", "status": "Official", "date": "2017-01-06", "country": "XW", "release-group": {"primary-type": "Single"}},
                 {"id": "japan", "title": "japan", "status": "Official", "date": "2017-03-01", "country": "JP", "release-group": {"primary-type": "Album"}},
                 {"id": "album", "title": "÷", "status": "Official", "date": "2017-03-03", "country": "XW", "release-group": {"id": "group", "primary-type": "Album"},
                  "media": [{"position": 1, "track": [{"number": "4", "title": "Shape of You"}]}]},
                 {"id": "bootleg", "title": "bootleg", "status": "Bootleg", "date": "2016-01-01", "country": "XW", "release-group": {"primary-type": "Album"}},
                 {"id": "chart", "title": "chart", "status": "Official", "date": "2016-12-01", "country": "XW", "artist-credit": [{"name": "Various Artists"}], "release-group": {"primary-type": "Album"}},
                 {"id": "box", "title": "box", "status": "Official", "date": "2016-12-01", "country": "XW", "track-count": 900, "release-group": {"primary-type": "Album"}}]}]}
            """
    }
}
