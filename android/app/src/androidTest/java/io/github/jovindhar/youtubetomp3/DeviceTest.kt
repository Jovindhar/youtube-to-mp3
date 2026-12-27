package io.github.jovindhar.youtubetomp3

import android.graphics.Bitmap
import android.media.MediaMetadataRetriever
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import java.io.ByteArrayOutputStream
import java.io.DataOutputStream
import java.io.File
import java.net.InetAddress
import java.net.ServerSocket
import kotlin.concurrent.thread

/** Checks on a real Android what can't be checked on a PC: yt-dlp, FFmpeg and the phone's music library. */
@RunWith(AndroidJUnit4::class)
class DeviceTest {
    private val context = InstrumentationRegistry.getInstrumentation().targetContext

    /** YouTube blocks test machines, so the sound comes from a small web server in this test. */
    @Test
    fun downloads_converts_tags_and_saves_a_song() = runBlocking {
        val folder = File(context.cacheDir, "test").apply { deleteRecursively() }
        val downloader = Downloader(context)
        downloader.prepare()
        val server = startServer(tone(seconds = 5))
        val progress = mutableListOf<Int>()
        val download = downloader.download("http://127.0.0.1:${server.localPort}/tone.wav", folder, 192) { _, percent -> percent?.let(progress::add) }
        assertEquals("tone", download.info.title)
        assertEquals(100, progress.last())

        val picture = ByteArrayOutputStream().also { Bitmap.createBitmap(50, 50, Bitmap.Config.ARGB_8888).compress(Bitmap.CompressFormat.JPEG, 90, it) }.toByteArray()
        val tagged = File(folder, "tagged.mp3")
        Tags.write(download.mp3, tagged, Song("Björk", "Tést 東京", "Album"), picture)
        val uri = SongStore(context).save(tagged, SongNames.fileName("Björk", "Tést 東京"))
        try {
            val media = MediaMetadataRetriever().apply { setDataSource(context, uri) }
            assertEquals("Tést 東京", media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_TITLE))
            assertEquals("Björk", media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ARTIST))
            assertEquals("audio/mpeg", media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_MIMETYPE))
            assertArrayEquals(picture, media.embeddedPicture)
            assertTrue(media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)!!.toInt() in 4900..5200)
            assertTrue(media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_BITRATE)!!.toInt() in 180_000..205_000)
        } finally {
            context.contentResolver.delete(uri, null, null)
            server.close()
        }
    }

    @Test
    fun the_queue_names_songs_and_can_be_cancelled() = runBlocking {
        val server = startServer(tone(seconds = 2))
        val silent = ServerSocket(0, 10, InetAddress.getByName("127.0.0.1")) // accepts, but never answers
        val answer = """{"recordings": [{"title": "Hello", "length": 2000, "artist-credit": [{"name": "Adele"}], "releases": [
            {"id": "r", "title": "25", "status": "Official", "date": "2015", "release-group": {"primary-type": "Album"},
             "media": [{"track": [{"number": "A2"}], "track-offset": 1}]}]}]}"""
        val picture = byteArrayOf(-1, -40, -1, 0, 0)
        val videoPicture = byteArrayOf(-1, -40, -1, 0, 1)
        val search = MusicBrainzSearch({ if ("coverartarchive" in it) picture else answer.toByteArray() }, 0)
        val queue = DownloadQueue(context, Settings(context), search = search, videoPicture = { videoPicture }, address = {
            if (it == "aaaaaaaaaaa") "http://127.0.0.1:${server.localPort}/Adele%20-%20Hello%20(Official%20Video).wav"
            else if (it == "ccccccccccc") "http://127.0.0.1:${server.localPort}/Nobody%20-%20Unknown.wav"
            else "http://127.0.0.1:${silent.localPort}/x.wav"
        })
        fun onMain(run: () -> Unit) = InstrumentationRegistry.getInstrumentation().runOnMainSync(run)
        onMain {
            queue.paste("https://youtu.be/aaaaaaaaaaa https://youtu.be/bbbbbbbbbbb https://youtu.be/aaaaaaaaaaa https://example.com")
            queue.start()
        }

        val song = withTimeout(120_000) { queue.items.first { all -> all.any { it.id == "aaaaaaaaaaa" && it.state.finished } }.first() }
        assertEquals(listOf("Adele - Hello", State.Done, "Done", null), listOf(song.title, song.state, song.status, song.detail))
        assertEquals("https://example.com", queue.links.value)
        assertEquals("Added 2, skipped 1 already in the list, 1 not a YouTube video or playlist.", queue.note.value)
        try {
            val media = MediaMetadataRetriever().apply { setDataSource(context, song.song) }
            assertEquals("25", media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ALBUM))
            assertArrayEquals(picture, media.embeddedPicture)
            assertEquals("2", media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_CD_TRACK_NUMBER))
        } finally {
            context.contentResolver.delete(song.song!!, null, null)
        }

        onMain {
            queue.links.value = "https://youtu.be/ccccccccccc"
            queue.start()
        }
        val unknown = withTimeout(120_000) { queue.items.first { all -> all.any { it.id == "ccccccccccc" && it.state.finished } }.last() }
        assertEquals(listOf("Nobody - Unknown", "Saved, but the song was not recognised"), listOf(unknown.title, unknown.status))
        try {
            assertArrayEquals(videoPicture, MediaMetadataRetriever().apply { setDataSource(context, unknown.song) }.embeddedPicture)
        } finally {
            context.contentResolver.delete(unknown.song!!, null, null)
        }

        onMain { queue.cancelAll() }
        withTimeout(20_000) { queue.items.first { all -> all.first { it.id == "bbbbbbbbbbb" }.state == State.Cancelled } }
        delay(1000) // for the clearing up
        assertFalse(queue.active)
        assertEquals(emptyList<File>(), File(context.cacheDir, "work").listFiles().orEmpty().toList())
        server.close()
        silent.close()
    }

    @Test
    fun explains_a_failed_download() = runBlocking {
        val downloader = Downloader(context)
        downloader.prepare()
        val problem = runCatching { downloader.download("http://127.0.0.1:9/x.mp3", File(context.cacheDir, "test2"), 128) { _, _ -> } }.exceptionOrNull()
        assertNotNull(problem)
        assertEquals("Connection problem. Check your internet, then retry", (problem as DownloadException).message)
    }

    private fun startServer(sound: ByteArray) = ServerSocket(0, 10, InetAddress.getByName("127.0.0.1")).also { server ->
        thread(isDaemon = true) { while (!server.isClosed) serve(server, sound) }
    }

    private fun serve(server: ServerSocket, body: ByteArray) = runCatching {
        server.accept().use { socket ->
            val request = generateSequence(socket.getInputStream().bufferedReader()::readLine).takeWhile { it != "" }.toList()
            socket.getOutputStream().apply {
                write("HTTP/1.1 200 OK\r\nContent-Type: audio/wav\r\nContent-Length: ${body.size}\r\nConnection: close\r\n\r\n".toByteArray())
                if (!request.first().startsWith("HEAD")) write(body)
                flush()
            }
        }
    }

    private fun tone(seconds: Int): ByteArray {
        val rate = 44100
        val samples = ByteArray(rate * seconds * 2)
        for (i in 0 until rate * seconds) {
            val level = (Math.sin(i * 2 * Math.PI * 440 / rate) * 8000).toInt()
            samples[i * 2] = level.toByte()
            samples[i * 2 + 1] = (level shr 8).toByte()
        }
        val wav = ByteArrayOutputStream()
        DataOutputStream(wav).apply {
            fun int(value: Int) = writeInt(Integer.reverseBytes(value))
            fun short(value: Int) = writeShort(java.lang.Short.reverseBytes(value.toShort()).toInt())
            writeBytes("RIFF"); int(36 + samples.size); writeBytes("WAVEfmt "); int(16)
            short(1); short(1); int(rate); int(rate * 2); short(2); short(16)
            writeBytes("data"); int(samples.size); write(samples)
        }
        return wav.toByteArray()
    }
}
