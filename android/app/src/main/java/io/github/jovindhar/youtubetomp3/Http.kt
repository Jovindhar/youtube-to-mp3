package io.github.jovindhar.youtubetomp3

import java.io.FileNotFoundException
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL

/** Fetches small files. */
object Http {
    private const val MAX_REDIRECTS = 6

    /** Throws [FileNotFoundException] when there is no such file, and another [IOException] when it can't be fetched. */
    fun get(address: String): ByteArray {
        var url = URL(address)
        repeat(MAX_REDIRECTS) {
            val connection = url.openConnection() as HttpURLConnection
            try {
                connection.instanceFollowRedirects = false // it would refuse the ones from https to http
                connection.connectTimeout = 15_000
                connection.readTimeout = 30_000
                connection.setRequestProperty("User-Agent", "SongNamer/1.0")
                when (val code = connection.responseCode) {
                    200 -> return connection.inputStream.use { it.readBytes() }
                    301, 302, 303, 307, 308 -> {
                        val next = connection.getHeaderField("Location") ?: throw IOException("Redirected to nowhere")
                        url = URL(URL(url, next).toString().replaceFirst("http://", "https://"))
                    }
                    404 -> throw FileNotFoundException(address)
                    else -> throw IOException("The server answered with code $code")
                }
            } finally {
                connection.disconnect()
            }
        }
        throw IOException("Redirected too often")
    }
}
