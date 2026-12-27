package io.github.jovindhar.youtubetomp3

import java.io.FileNotFoundException
import java.io.IOException

/** The picture of a video, for songs without album art. */
object VideoPicture {
    // The largest first. Not every video has the first two, but all have the last.
    private val sizes = listOf("maxresdefault", "hq720", "mqdefault")

    /** Returns a JPEG, or null when it can't be fetched. */
    fun get(videoId: String, fetch: (String) -> ByteArray = Http::get): ByteArray? {
        for (size in sizes) {
            try {
                return fetch("https://i.ytimg.com/vi/$videoId/$size.jpg")
            } catch (_: FileNotFoundException) {
            } catch (_: IOException) {
                return null
            }
        }
        return null
    }
}
