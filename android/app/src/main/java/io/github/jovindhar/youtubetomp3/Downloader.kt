package io.github.jovindhar.youtubetomp3

import android.content.Context
import com.yausername.ffmpeg.FFmpeg
import com.yausername.youtubedl_android.YoutubeDL
import com.yausername.youtubedl_android.YoutubeDLException
import com.yausername.youtubedl_android.YoutubeDLRequest
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.runInterruptible
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.security.MessageDigest

/** A problem in words that a person can act on, with the technical text in [detail]. */
class DownloadException(message: String, val detail: String) : Exception(message)

data class VideoInfo(
    val title: String,
    val channel: String = "",
    val artist: String = "",
    val track: String = "",
    val seconds: Int = 0,
)

class Download(val mp3: File, val info: VideoInfo, val picture: File?)

/** Runs yt-dlp to list playlists and turn one video into one MP3. */
class Downloader(private val context: Context) {
    private val ytDlp = File(context.noBackupFilesDir, "${YoutubeDL.baseName}/${YoutubeDL.ytdlpDirName}/${YoutubeDL.ytdlpBin}")
    private var updated = 0L

    /** Unpacks Python, FFmpeg and yt-dlp when the app is new. Later calls return at once. */
    suspend fun prepare() = withContext(Dispatchers.IO) {
        YoutubeDL.init(context)
        FFmpeg.init(context)
    }

    /**
     * Gets the newest yt-dlp, because YouTube regularly changes in ways that stop an older one.
     * Must not run during a download, which would find its program replaced half-way.
     */
    suspend fun update(force: Boolean) = withContext(Dispatchers.IO) {
        val now = System.currentTimeMillis()
        if (!force && now - updated in 0..UPDATE_EVERY_MS) return@withContext
        try {
            val expected = String(Http.get("$RELEASE/SHA2-256SUMS")).lines()
                .map { it.trim().split(Regex("\\s+")) }.firstOrNull { it.size == 2 && it[1] == "yt-dlp" }?.get(0)
                ?: throw IOException("The checksum of yt-dlp is missing")
            if (sha256(ytDlp.readBytes()) != expected) {
                val newest = Http.get("$RELEASE/yt-dlp")
                if (sha256(newest) != expected) throw IOException("yt-dlp arrived damaged")
                val arrived = File(ytDlp.path + ".new")
                arrived.writeBytes(newest)
                if (!arrived.renameTo(ytDlp)) throw IOException("yt-dlp could not be replaced")
            }
            updated = now
        } catch (_: IOException) {
            // The one that is already here may still work. If not, the download says why.
        }
    }

    suspend fun listPlaylist(url: String): List<Pair<String, String>> {
        val request = YoutubeDLRequest(url).addOption("--flat-playlist").addOption("--print", "%(id)s\t%(title)s")
        return run(request).lines().filter { '\t' in it }.map { it.substringBefore('\t') to it.substringAfter('\t') }
    }

    /** Downloads and converts one video into [folder]. [onProgress] gets the title once it is known, and the percentage. */
    suspend fun download(url: String, folder: File, bitrate: Int, onProgress: (title: String?, percent: Int?) -> Unit): Download {
        folder.mkdirs()
        val request = YoutubeDLRequest(url)
            .addOption("--no-playlist")
            .addOption("--format", "bestaudio/best")
            .addOption("--extract-audio").addOption("--audio-format", "mp3").addOption("--audio-quality", "${bitrate}K")
            .addOption("--write-thumbnail").addOption("--convert-thumbnails", "jpg")
            .addOption("--paths", folder.path).addOption("--output", "audio.%(ext)s")
            .addOption("--no-simulate").addOption("--progress").addOption("--newline")
            .addOption("--print", "before_dl:$INFO%(.{title,channel,uploader,artist,track,duration})j")
            .addOption("--progress-template", "download:$PROGRESS%(progress._percent_str)s")
        var info: VideoInfo? = null
        run(request) { line ->
            if (line.startsWith(INFO)) info = readInfo(line.removePrefix(INFO)).also { onProgress(it.title, null) }
            else if (line.startsWith(PROGRESS)) line.removePrefix(PROGRESS).trim().trimEnd('%').toFloatOrNull()?.let { onProgress(null, it.toInt()) }
        }
        val mp3 = File(folder, "audio.mp3")
        val known = info
        if (!mp3.exists() || known == null) throw DownloadException("No MP3 was produced", "yt-dlp finished without creating an MP3 file.")
        return Download(mp3, known, File(folder, "audio.jpg").takeIf(File::exists))
    }

    private suspend fun run(request: YoutubeDLRequest, onLine: (String) -> Unit = {}): String {
        request.addOption("--ignore-config").addOption("--encoding", "utf-8").addOption("--color", "never")
        try {
            // Cancelling interrupts the wait, upon which the library stops yt-dlp.
            return runInterruptible(Dispatchers.IO) { YoutubeDL.execute(request) { _, _, line -> onLine(line) }.out }
        } catch (e: YoutubeDLException) {
            val all = e.message.orEmpty()
            val errors = all.lines().filter { it.startsWith("ERROR:") }.joinToString("\n").ifEmpty { all.trim() }
            throw DownloadException(explain(errors), errors)
        }
    }

    companion object {
        private const val RELEASE = "https://github.com/yt-dlp/yt-dlp/releases/latest/download"
        private const val UPDATE_EVERY_MS = 6 * 60 * 60 * 1000L
        private const val INFO = "INFO|"
        private const val PROGRESS = "PROG|"

        private fun sha256(bytes: ByteArray) =
            MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02x".format(it) }

        fun readInfo(json: String): VideoInfo {
            val all = JSONObject(json)
            fun text(name: String) = if (all.isNull(name)) "" else all.optString(name)
            return VideoInfo(text("title"), text("channel").ifEmpty { text("uploader") }, text("artist"), text("track"), all.optInt("duration"))
        }

        /** Turns yt-dlp's error text into something a person can act on. */
        fun explain(error: String): String {
            fun has(vararg texts: String) = texts.any { error.contains(it, ignoreCase = true) }
            return when {
                has("not a bot", "429") -> "YouTube is limiting downloads. Wait a while, then retry"
                has("confirm your age") -> "Age-restricted, needs a YouTube sign-in"
                has("members-only", "members only", "Join this channel") -> "Members-only video"
                has("Private video", "video is private") -> "Private video"
                has("in your country", "not made this video available") -> "Not available in your country"
                has("live event will begin", "Premieres in") -> "Not published yet"
                has("unavailable", "been removed", "does not exist", "terminated") -> "Video unavailable"
                has("No space left") -> "The phone is full"
                has("getaddrinfo", "timed out", "Unable to connect", "Failed to resolve", "Connection", "No address associated") ->
                    "Connection problem. Check your internet, then retry"
                else -> "Failed. Tap for details"
            }
        }
    }
}
