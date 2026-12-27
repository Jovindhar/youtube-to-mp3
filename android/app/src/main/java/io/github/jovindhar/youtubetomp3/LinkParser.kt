package io.github.jovindhar.youtubetomp3

import java.net.URI
import java.net.URLDecoder

data class YouTubeLink(val id: String, val isPlaylist: Boolean) {
    val url get() = if (isPlaylist) "https://www.youtube.com/playlist?list=$id" else "https://www.youtube.com/watch?v=$id"
}

data class ParseResult(val links: List<YouTubeLink>, val duplicates: Int, val unrecognised: List<String>)

/** Finds YouTube links in any pasted text and normalises them. */
object LinkParser {
    private val url = Regex(
        """(?:https?://)?(?:[a-z0-9-]+\.)*(?:youtube\.com|youtube-nocookie\.com|youtu\.be)/[^\s<>"'|]+|https?://[^\s<>"'|]+""",
        RegexOption.IGNORE_CASE)
    private val gluedLinks = Regex("""(?<=\S)(?=https?://)""", RegexOption.IGNORE_CASE)
    private val videoId = Regex("[A-Za-z0-9_-]{11}")
    private val playlistId = Regex("[A-Za-z0-9_-]{2,}")

    fun parse(text: String): ParseResult {
        val links = LinkedHashSet<YouTubeLink>()
        val bad = mutableListOf<String>()
        var duplicates = 0
        // Links pasted without a line break between them would otherwise be read as one.
        for (match in url.findAll(gluedLinks.replace(text, " "))) {
            val raw = match.value.trimEnd('.', ',', ';', ')', ']', '}', '!')
            val link = parseOne(raw)
            if (link == null) bad += raw else if (!links.add(link)) duplicates++
        }
        return ParseResult(links.toList(), duplicates, bad)
    }

    private fun parseOne(raw: String): YouTubeLink? {
        val uri = runCatching { URI(if ("://" in raw) raw else "https://$raw") }.getOrNull() ?: return null
        val host = uri.host?.lowercase() ?: return null
        val parts = uri.rawPath.orEmpty().split('/').filter { it.isNotEmpty() }
        val query = readQuery(uri.rawQuery.orEmpty())

        if (isHost(host, "youtu.be")) return video(parts.firstOrNull())
        if (!isHost(host, "youtube.com") && !isHost(host, "youtube-nocookie.com")) return null

        // A video opened from inside a playlist means that one video, not the whole list.
        video(query["v"])?.let { return it }
        if (parts.size >= 2 && parts[0].lowercase() in setOf("shorts", "live", "embed", "v")) video(parts[1])?.let { return it }
        return query["list"]?.takeIf(playlistId::matches)?.let { YouTubeLink(it, true) }
    }

    private fun isHost(host: String, domain: String) = host == domain || host.endsWith(".$domain")

    private fun video(id: String?) = id?.takeIf(videoId::matches)?.let { YouTubeLink(it, false) }

    private fun readQuery(query: String): Map<String, String> = query.replace("&amp;", "&").split('&')
        .filter { it.indexOf('=') > 0 }.reversed() // so that the first of two equal names wins
        .associate { it.substringBefore('=') to runCatching { URLDecoder.decode(it.substringAfter('='), "UTF-8") }.getOrDefault("") }
}
