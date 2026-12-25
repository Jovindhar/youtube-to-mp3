package io.github.jovindhar.youtubetomp3

import android.media.MediaMetadataRetriever
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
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
        val sound = tone(seconds = 5)
        val server = ServerSocket(0, 10, InetAddress.getByName("127.0.0.1"))
        thread(isDaemon = true) { while (true) serve(server, sound) }

        val progress = mutableListOf<Int>()
        val download = downloader.download("http://127.0.0.1:${server.localPort}/tone.wav", folder, 192) { _, percent -> percent?.let(progress::add) }
        assertEquals("tone", download.info.title)
        assertEquals(100, progress.last())

        val tagged = File(folder, "tagged.mp3")
        Tags.write(download.mp3, tagged, Song("Björk", "Tést 東京", "Album"), null)
        val uri = SongStore(context).save(tagged, SongNames.fileName("Björk", "Tést 東京"))
        try {
            val media = MediaMetadataRetriever().apply { setDataSource(context, uri) }
            assertEquals("Tést 東京", media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_TITLE))
            assertEquals("Björk", media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ARTIST))
            assertEquals("audio/mpeg", media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_MIMETYPE))
            assertTrue(media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)!!.toInt() in 4900..5200)
            assertTrue(media.extractMetadata(MediaMetadataRetriever.METADATA_KEY_BITRATE)!!.toInt() in 180_000..205_000)
        } finally {
            context.contentResolver.delete(uri, null, null)
            server.close()
        }
    }

    @Test
    fun explains_a_failed_download() = runBlocking {
        val downloader = Downloader(context)
        downloader.prepare()
        val problem = runCatching { downloader.download("http://127.0.0.1:9/x.mp3", File(context.cacheDir, "test2"), 128) { _, _ -> } }.exceptionOrNull()
        assertNotNull(problem)
        assertEquals("Connection problem. Check your internet, then retry", (problem as DownloadException).message)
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
