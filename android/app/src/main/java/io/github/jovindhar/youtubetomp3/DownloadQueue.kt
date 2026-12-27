package io.github.jovindhar.youtubetomp3

import android.content.Context
import android.net.Uri
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit
import kotlinx.coroutines.withContext
import java.io.File
import java.io.IOException
import java.util.UUID

enum class State(val finished: Boolean = false) { Waiting, Downloading, Naming, Done(true), Failed(true), Cancelled(true) }

/** One row of the list. */
data class Item(
    val id: String,
    val title: String,
    val state: State = State.Waiting,
    val status: String = "Waiting",
    val percent: Int? = null,
    /** Where the song is, once it is saved. */
    val song: Uri? = null,
    /** The technical text of a problem. */
    val detail: String? = null,
    /** False when the song was saved under the video's own name, although a better one was looked for. */
    val named: Boolean = true,
)

/** Everything that is being downloaded. It lives as long as the app, so that turning the phone or leaving the app changes nothing. */
class DownloadQueue(
    private val context: Context,
    private val settings: Settings,
    private val downloader: Downloader = Downloader(context),
    private val search: MusicBrainzSearch = MusicBrainzSearch(),
    private val videoPicture: (id: String) -> ByteArray? = { VideoPicture.get(it) },
    private val address: (id: String) -> String = { YouTubeLink(it, false).url },
) {
    // Jobs are only started and stopped on the main thread, so they can't get in each other's way.
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val store = SongStore(context)
    private val work = File(context.cacheDir, "work")
    private val jobs = mutableMapOf<String, Job>()
    private val room = Semaphore(MAX_PARALLEL)
    private var adding: Job? = null

    private val _items = MutableStateFlow(emptyList<Item>())
    val items = _items.asStateFlow()

    /** What happens before downloads start, such as reading a playlist. */
    private val _preparing = MutableStateFlow<String?>(null)
    val preparing = _preparing.asStateFlow()

    /** What to tell about the links that were pasted last. */
    private val _note = MutableStateFlow<String?>(null)
    val note = _note.asStateFlow()

    /** The text in the box for links. */
    val links = MutableStateFlow("")

    val active get() = _preparing.value != null || _items.value.any { !it.state.finished }

    init {
        work.deleteRecursively() // left behind if the app was stopped half-way
    }

    /** Adds links to the box, each on its own line. */
    fun paste(text: String) = links.update { if (it.isBlank()) text.trim() else it.trimEnd() + "\n" + text.trim() }

    /** Downloads everything in the box. */
    fun start() {
        val parsed = LinkParser.parse(links.value)
        if (parsed.links.isEmpty()) {
            _note.value = if (links.value.isBlank()) "Paste some YouTube links first." else "No YouTube links were found in that text."
            return
        }
        prepareAnd(force = false) {
            links.value = "" // they are being used now, so new ones can be pasted
            val unreadable = mutableListOf<String>()
            var added = 0
            var duplicates = parsed.duplicates
            fun count(isNew: Boolean) = if (isNew) added++ else duplicates++
            for ((index, link) in parsed.links.withIndex()) {
                if (!link.isPlaylist) {
                    count(add(link.id, link.url))
                    continue
                }
                _preparing.value = "Reading playlist…"
                try {
                    downloader.listPlaylist(link.url).forEach { (id, title) -> count(add(id, title)) }
                } catch (_: DownloadException) {
                    unreadable += link.url
                } catch (e: CancellationException) {
                    paste(parsed.links.drop(index).joinToString("\n") { it.url })
                    throw e
                }
            }
            val skipped = listOfNotNull(
                duplicates.takeIf { it > 0 }?.let { "$it already in the list" },
                parsed.unrecognised.size.takeIf { it > 0 }?.let { "$it not a YouTube video or playlist" },
                unreadable.size.takeIf { it > 0 }?.let { if (it == 1) "1 playlist that could not be read" else "$it playlists that could not be read" })
            if (skipped.isNotEmpty()) _note.value = "Added $added, skipped ${skipped.joinToString()}."
            // Leave anything that was not used in the box, so nothing pasted is silently lost.
            (parsed.unrecognised + unreadable).takeIf { it.isNotEmpty() }?.let { paste(it.joinToString("\n")) }
        }
    }

    fun retry(which: (Item) -> Boolean = { it.state == State.Failed }) {
        val again = _items.value.filter { it.state in setOf(State.Failed, State.Cancelled) && which(it) }
        // A newer yt-dlp is the most likely cure for a failed download.
        if (again.isNotEmpty()) prepareAnd(force = true) { again.forEach { launch(it.id) } }
    }

    fun cancel(id: String) {
        jobs[id]?.cancel()
    }

    fun cancelAll() {
        adding?.cancel()
        // The last ones first, otherwise a cancelled download would let the next one start.
        _items.value.asReversed().forEach { cancel(it.id) }
    }

    fun clearFinished() {
        _items.update { all -> all.filter { !it.state.finished || it.state == State.Failed } }
        _note.value = null
    }

    private fun prepareAnd(force: Boolean, then: suspend () -> Unit) {
        if (_preparing.value != null) return
        val idle = !active
        _note.value = null
        _preparing.value = "Getting ready…"
        DownloadService.start(context)
        adding = scope.launch {
            try {
                downloader.prepare()
                if (idle) downloader.update(force)
                then()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                _note.value = "The downloader could not be started. ${e.cause?.message ?: e.message}"
            } finally {
                _preparing.value = null
            }
        }
    }

    private fun add(id: String, title: String): Boolean {
        if (_items.value.any { it.id == id }) return false
        _items.update { it + Item(id, title) }
        launch(id)
        return true
    }

    private fun change(id: String, change: (Item) -> Item) = _items.update { all -> all.map { if (it.id == id) change(it) else it } }

    private fun launch(id: String) {
        change(id) { it.copy(state = State.Waiting, status = "Waiting", percent = null, detail = null) }
        // Undispatched, so that the songs queue up in the order of the list, and each can be cancelled from the start.
        jobs[id] = scope.launch(start = CoroutineStart.UNDISPATCHED) {
            val folder = File(work, UUID.randomUUID().toString())
            try {
                val options = settings.options.value
                val download = room.withPermit { download(id, folder, options.bitrate) }
                finish(id, download, options)
            } catch (e: CancellationException) {
                change(id) { it.copy(state = State.Cancelled, status = "Cancelled", percent = null) }
                throw e
            } catch (e: DownloadException) {
                change(id) { it.copy(state = State.Failed, status = e.message!!, percent = null, detail = e.detail) }
            } catch (e: Exception) {
                change(id) { it.copy(state = State.Failed, status = "The song could not be saved", percent = null, detail = e.toString()) }
            } finally {
                folder.deleteRecursively()
            }
        }
    }

    private suspend fun download(id: String, folder: File, bitrate: Int): Download {
        change(id) { it.copy(state = State.Downloading, status = "Starting…") }
        return downloader.download(address(id), folder, bitrate) { title, percent ->
            change(id) {
                when {
                    title != null -> it.copy(title = title)
                    percent == null || it.state != State.Downloading -> it
                    percent >= 100 -> it.copy(status = "Converting to MP3…", percent = 100)
                    else -> it.copy(status = "Downloading $percent%", percent = percent)
                }
            }
        }
    }

    private suspend fun finish(id: String, download: Download, options: Options) {
        var song: Song? = null
        var trouble: String? = null
        if (options.fixNames) {
            change(id) { it.copy(state = State.Naming, status = "Finding its name and album art…", percent = null) }
            try {
                for ((artist, title) in Naming.guesses(download.info)) {
                    song = withContext(Dispatchers.Default) { search.find(artist, title, download.info.seconds) }
                    if (song != null) break
                }
            } catch (e: IOException) {
                trouble = "${e.message} It provides the names and album art, and is often too busy."
            }
        }
        val cover = song?.let { search.cover(it) }
        val final = song ?: Naming.fromVideo(download.info)
        var hasPicture = false
        val uri = withContext(Dispatchers.IO) {
            val picture = cover ?: if (options.videoPicture) videoPicture(id) else null
            val tagged = File(download.mp3.parentFile, "tagged.mp3")
            hasPicture = picture != null
            Tags.write(download.mp3, tagged, final, picture)
            store.save(tagged, SongNames.fileName(final.artist, final.title))
        }
        change(id) {
            it.copy(
                title = if (final.artist == "") final.title else "${final.artist} - ${final.title}",
                state = State.Done, percent = null, song = uri, detail = trouble, named = song != null || !options.fixNames,
                status = when {
                    trouble != null -> "Saved, but its name could not be checked"
                    !options.fixNames -> "Done"
                    song == null -> "Saved, but the song was not recognised"
                    !hasPicture -> "Done, but no album art was found"
                    else -> "Done"
                })
        }
    }

    private companion object {
        // More than a few at once makes YouTube more likely to refuse downloads, and is a lot for a phone.
        const val MAX_PARALLEL = 2
    }
}
