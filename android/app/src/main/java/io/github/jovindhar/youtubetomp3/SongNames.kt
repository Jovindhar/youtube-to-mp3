package io.github.jovindhar.youtubetomp3

import java.text.Normalizer

/** Makes sense of the many ways in which the same artist and title get written. */
object SongNames {
    // "(Official Video)" and the like, but not "(Official Remix)", which is a different version of a song.
    // Something must come before it, so a title is never emptied.
    private const val NOISE =
        """(?<=\S)\s*[(\[](?![^)\]]*\b(?:remix|live|acoustic|cover|instrumental|karaoke|slowed|sped)\b)""" +
        """[^)\]]*\b(?:offici[ae]l|oficial|lyrics?|visuali[sz]er|audio|video|m/?v|remaster(?:ed)?|hd|hq|4k)\b[^)\]]*[)\]]"""

    // "ft. Someone", with or without brackets.
    private const val FEATURING =
        """(?<=\S)\s+(?:[(\[](?:ft|feat|featuring)\b[^)\]]*[)\]]|(?:ft|feat|featuring)\b.*?(?=\s*[(\[]|$))"""

    private val noise = Regex(NOISE, RegexOption.IGNORE_CASE)
    private val extras = Regex("""$NOISE|$FEATURING|(?<=\S)\s+\|.*$""", RegexOption.IGNORE_CASE)
    private val channelSuffix = Regex("""(?: - Topic|VEVO)$""")
    private val dash = Regex("""\s+[-–—]\s+""")
    private val betweenArtists =
        Regex("""\s*[,;/+]\s*|\s+(?:&|and|x|vs\.?|with|ft\.?|feat\.?|featuring)\s+""", RegexOption.IGNORE_CASE)
    private val leadingThe = Regex("""^the\s+(?=\S)""", RegexOption.IGNORE_CASE)
    private const val MAX_FILE_NAME = 120

    /** Leaves only the title of something like "Hello (Official Video) ft. Someone | New 2024". */
    fun cleanTitle(title: String) = extras.replace(title, "").trim()

    /** Removes only "(Official Video)" and the like, which nobody wants in the name of a song. */
    fun withoutNoise(title: String) = noise.replace(title, "").trim()

    fun cleanChannel(channel: String) = channelSuffix.replace(channel, "").trim()

    /** Reads artist and title from a video title such as "Adele - Hello (Official Video)". */
    fun split(videoTitle: String): Pair<String, String>? = dash.split(videoTitle.trim(), 2)
        .takeIf { it.size == 2 && it.all(String::isNotBlank) }?.let { it[0] to it[1] }

    /** What two spellings of the same name have in common: no case, accents, punctuation or "The". */
    fun key(name: String): String =
        Normalizer.normalize(leadingThe.replace(name.trim(), "").replace("&", "and"), Normalizer.Form.NFKD)
            .filter(Char::isLetterOrDigit).lowercase()

    /** The keys of everyone in "Mark Ronson ft. Bruno Mars", and of the text as a whole. */
    fun artistKeys(artist: String): Set<String> =
        (betweenArtists.split(artist) + artist).map(::key).filter { it != "" }.toSet()

    /** Makes "Artist - Title" safe to use as a file name, also on a memory card or a Windows PC. */
    fun fileName(artist: String, title: String): String {
        val name = (if (artist == "") title else "$artist - $title")
            .replace(": ", " - ").replace(Regex("""[:/\\|]"""), "-").replace('"', '\'')
            .filter { !it.isISOControl() && it !in "<>?*" }.trim().trimStart('.')
        return shorten(name).ifEmpty { "Song" }
    }

    // File names are limited to 255 bytes, and a letter can take several.
    private fun shorten(name: String): String {
        var short = name.take(MAX_FILE_NAME)
        while (short.toByteArray().size > 230) short = short.dropLast(1)
        if (short.lastOrNull()?.isHighSurrogate() == true) short = short.dropLast(1)
        return short.trimEnd(' ', '.')
    }
}
