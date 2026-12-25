package io.github.jovindhar.youtubetomp3

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.io.FileNotFoundException
import java.io.IOException
import java.net.URLEncoder
import kotlin.math.abs

/** What MusicBrainz knows about a song, on the album or single it is filed under. */
data class Song(
    val artist: String,
    val title: String,
    val album: String = "",
    val albumArtist: String = "",
    val year: String = "",
    val track: String = "",
    val releaseId: String = "",
    val releaseGroupId: String = "",
)

/** Finds songs on MusicBrainz by artist and title. A port of the search in the Windows app, so keep them alike. */
class MusicBrainzSearch(
    private val fetch: (String) -> ByteArray = Http::get,
    private val pauseMs: Long = 1100, // MusicBrainz allows one request per second
) {
    private val oneAtATime = Mutex()

    /**
     * Returns the song only when both artist and title are the same, as a wrong name is worse than none.
     * Throws an [IOException] when MusicBrainz can't be reached.
     */
    suspend fun find(artist: String, title: String, seconds: Int): Song? {
        val clean = SongNames.cleanTitle(title)
        val titleKey = SongNames.key(clean)
        val artists = SongNames.artistKeys(artist)
        if (titleKey == "" || artists.isEmpty()) return null

        return search(query(artist, clean, seconds * 1000L)).objects("recordings")
            .filter { SongNames.key(SongNames.cleanTitle(it.getString("title"))) == titleKey }
            .filter { recording -> credited(recording).any { it in artists } }
            .flatMap { recording -> recording.objects("releases").map { Candidate(recording, it) } }
            .minWithOrNull(compareBy(
                { candidate -> credited(candidate.recording).let { names -> artists.count { it !in names } } },
                { isOtherVersion(it.recording) },
                { it.release.text("status") !in setOf("", "Official") },
                { kind(it.release, titleKey, artists) },
                { abs(it.recording.optLong("length") - seconds * 1000L) > TOLERANCE_MS },
                { it.release.text("date").take(4).ifEmpty { "9999" } },
                // Among editions of one album, a worldwide or English one has the title in its usual spelling.
                { it.release.text("country") !in setOf("XW", "US", "GB", "XE") },
                { it.release.text("date") },
            ))?.toSong()
    }

    /** The front cover, or null when there is none. */
    suspend fun cover(song: Song): ByteArray? {
        for (path in listOf("release/${song.releaseId}", "release-group/${song.releaseGroupId}")) {
            if (path.endsWith("/")) continue
            for (attempt in 1..3) {
                try {
                    return withContext(Dispatchers.IO) { fetch("https://coverartarchive.org/$path/front-500") }
                } catch (_: FileNotFoundException) {
                    break
                } catch (_: IOException) {
                    delay(pauseMs * attempt)
                }
            }
        }
        return null
    }

    private suspend fun search(query: String): JSONObject = oneAtATime.withLock {
        val url = "https://musicbrainz.org/ws/2/recording?fmt=json&limit=100&query=" + URLEncoder.encode(query, "UTF-8")
        for (attempt in 1..MAX_ATTEMPTS) {
            delay(pauseMs * attempt)
            // It is often too busy to answer, but only for a moment.
            try {
                return withContext(Dispatchers.IO) { JSONObject(String(fetch(url))) }
            } catch (_: IOException) {
            } catch (_: JSONException) {
            }
        }
        throw IOException("MusicBrainz could not be reached.")
    }

    private fun query(artist: String, title: String, length: Long): String {
        // Songs of about the same length come first, because only the first hundred are returned.
        val from = maxOf(0, length - TOLERANCE_MS)
        return "+recording:\"${plain(title)}\" +artist:(${plain(artist).lowercase()}) +status:official dur:[$from TO ${length + TOLERANCE_MS}]"
    }

    // Characters that mean something in a search are left out. Lower case keeps "and" and "or" ordinary words.
    private fun plain(text: String) = searchSyntax.replace(text, " ").trim()

    private class Candidate(val recording: JSONObject, val release: JSONObject) {
        fun toSong(): Song {
            val artist = creditText(recording)
            return Song(
                artist = artist,
                title = recording.getString("title"),
                album = release.text("title"),
                albumArtist = creditText(release).ifEmpty { artist },
                year = release.text("date").take(4),
                track = release.objects("media").firstOrNull()?.let(::trackNumber).orEmpty(),
                releaseId = release.text("id"),
                releaseGroupId = release.optJSONObject("release-group")?.text("id").orEmpty(),
            )
        }
    }

    private companion object {
        const val MAX_ATTEMPTS = 8
        const val TOLERANCE_MS = 10_000L
        val searchSyntax = Regex("""[^\p{L}\p{M}\p{N}'’.]+""")
        val otherVersion = Regex("""\b(?:live|remix|acoustic|instrumental|karaoke|demo|cappella|cover|edit)\b""", RegexOption.IGNORE_CASE)

        // Sides of a record are numbered A1, B1 and so on, which players don't understand.
        fun trackNumber(medium: JSONObject) = medium.objects("track").firstOrNull()?.text("number")?.takeIf { it.toIntOrNull() != null }
            ?: if (medium.has("track-offset")) "${medium.getInt("track-offset") + 1}" else ""

        fun creditText(of: JSONObject) = of.objects("artist-credit").joinToString("") { it.text("name") + it.text("joinphrase") }

        fun credited(of: JSONObject) =
            of.objects("artist-credit").map { SongNames.key(it.text("name")) }.toSet() + SongNames.key(creditText(of))

        fun isOtherVersion(recording: JSONObject) =
            recording.optBoolean("video") || otherVersion.containsMatchIn(recording.text("disambiguation"))

        // The original album has the cover people expect, then the song's own single. Compilations come last.
        fun kind(release: JSONObject, titleKey: String, artists: Set<String>): Int {
            if (release.optInt("track-count") > 100) return 5
            if (release.objects("artist-credit").isNotEmpty() && credited(release).none { it in artists }) return 5
            val group = release.optJSONObject("release-group") ?: return 5
            val more = group.optJSONArray("secondary-types")?.let { all -> List(all.length()) { all.getString(it) } }.orEmpty()
            if (more == listOf("Soundtrack")) return 3
            if (more.isNotEmpty()) return 5
            return when (group.text("primary-type")) {
                "Album" -> 0
                "Single" -> if (SongNames.key(release.text("title")) == titleKey) 1 else 4 // 4: the other side of another single
                "EP" -> 2
                else -> 5
            }
        }

        fun JSONObject.objects(name: String): List<JSONObject> =
            (optJSONArray(name) ?: JSONArray()).let { all -> List(all.length()) { all.getJSONObject(it) } }

        fun JSONObject.text(name: String): String = if (isNull(name)) "" else optString(name)
    }
}
