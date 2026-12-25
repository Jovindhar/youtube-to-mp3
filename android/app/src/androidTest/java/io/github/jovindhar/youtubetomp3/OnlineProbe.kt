package io.github.jovindhar.youtubetomp3

import android.util.Log
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import kotlinx.coroutines.runBlocking
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File

/** TEMPORARY: not for main. */
@RunWith(AndroidJUnit4::class)
class OnlineProbe {
    private val context = InstrumentationRegistry.getInstrumentation().targetContext
    private fun log(text: String) = text.lines().forEach { Log.i("PROBE", it) }

    @Test
    fun names() = runBlocking {
        val search = MusicBrainzSearch()
        for ((title, channel, seconds) in listOf(
            Triple("Adele - Hello (Official Music Video)", "AdeleVEVO", 367),
            Triple("Coldplay - Yellow (Official Video)", "Coldplay", 273),
            Triple("Shape of You", "Ed Sheeran - Topic", 234),
            Triple("Rema, Selena Gomez - Calm Down (Official Music Video)", "RemaVEVO", 240),
            Triple("My holiday video 2", "Someone", 60))) {
            val start = System.currentTimeMillis()
            val result = runCatching {
                Naming.guesses(VideoInfo(title, channel)).firstNotNullOfOrNull { search.find(it.first, it.second, seconds) }
            }
            val cover = result.getOrNull()?.let { search.cover(it) }
            log("$title => $result cover=${cover?.size} ${System.currentTimeMillis() - start} ms")
        }
    }

    @Test
    fun youtube() = runBlocking {
        val downloader = Downloader(context)
        var start = System.currentTimeMillis()
        fun took() = "${System.currentTimeMillis() - start} ms".also { start = System.currentTimeMillis() }
        downloader.prepare(); log("prepare ${took()}")
        downloader.update(false); log("update ${took()}")
        log("version " + com.yausername.youtubedl_android.YoutubeDL.execute(
            com.yausername.youtubedl_android.YoutubeDLRequest(emptyList<String>()).addOption("--version")).out.trim() + " " + took())
        for (id in listOf("jNQXAC9IVRw", "YQHsXMglC9A")) {
            val result = runCatching { downloader.download("https://www.youtube.com/watch?v=$id", File(context.cacheDir, "yt$id"), 192) { _, _ -> } }
            val failure = result.exceptionOrNull()
            log("$id ${took()} ${result.getOrNull()?.let { "${it.info} mp3=${it.mp3.length()} picture=${it.picture?.length()}" }} $failure ${(failure as? DownloadException)?.detail}")
        }
        log("playlist " + runCatching { downloader.listPlaylist("https://www.youtube.com/playlist?list=PLMC9KNkIncKtPzgY-5rmhvj7fax8fdxoj") }
            .let { r -> r.getOrNull()?.let { "${it.size} ${it.take(2)}" } ?: r.exceptionOrNull() } + " " + took())
    }
}
