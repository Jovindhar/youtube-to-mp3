package io.github.jovindhar.youtubetomp3

import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Environment
import android.provider.MediaStore
import java.io.File
import java.io.IOException

/** Saves songs where every music app on the phone finds them. */
class SongStore(private val context: Context) {
    /** Adds a song. Android itself puts (1), (2) and so on behind a name that is taken. */
    fun save(mp3: File, name: String): Uri {
        val resolver = context.contentResolver
        val values = ContentValues().apply {
            put(MediaStore.Audio.Media.DISPLAY_NAME, "$name.mp3")
            put(MediaStore.Audio.Media.MIME_TYPE, "audio/mpeg")
            put(MediaStore.Audio.Media.RELATIVE_PATH, FOLDER)
            put(MediaStore.Audio.Media.IS_PENDING, 1) // hidden from other apps until it is complete
        }
        val uri = resolver.insert(MediaStore.Audio.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY), values)
            ?: throw IOException("Android did not accept the file.")
        try {
            (resolver.openOutputStream(uri) ?: throw IOException("Android did not open the file.")).use { out ->
                mp3.inputStream().use { it.copyTo(out) }
            }
            resolver.update(uri, ContentValues().apply { put(MediaStore.Audio.Media.IS_PENDING, 0) }, null, null)
            return uri
        } catch (e: Exception) {
            resolver.delete(uri, null, null)
            throw e
        }
    }

    companion object {
        val FOLDER = "${Environment.DIRECTORY_MUSIC}/YouTube to MP3"
    }
}
