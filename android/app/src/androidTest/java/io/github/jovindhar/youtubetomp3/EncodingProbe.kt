package io.github.jovindhar.youtubetomp3

import android.media.MediaMetadataRetriever
import android.provider.MediaStore
import android.util.Log
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File

/** TEMPORARY: not for main. */
@RunWith(AndroidJUnit4::class)
class EncodingProbe {
    @Test
    fun encodings() {
        val context = InstrumentationRegistry.getInstrumentation().targetContext
        val frame = byteArrayOf(-1, -5, -112, 0) + ByteArray(413)
        val plain = File(context.cacheDir, "p.mp3").apply { writeBytes((1..200).fold(byteArrayOf()) { all, _ -> all + frame }) }
        for (song in listOf(
            Song("Björk", "Tést 東京", "Album"),
            Song("Beyoncé", "Halo", "I Am… Sasha Fierce", "Beyoncé"),
            Song("Beyoncé", "Déjà Vu", "B’Day", "Beyoncé"),
            Song("Björk", "Jóga", "Homogenic", "Björk"),
            Song("Björk", "Jóga"),
            Song("Beyoncé", "Halo"),
            Song("a‐ha", "Take On Me", "Hunting High and Low", "a‐ha"),
            Song("Sigur Rós", "Hoppípolla", "Takk…", "Sigur Rós"),
            Song("Ed Sheeran", "Shape of You", "÷", "Ed Sheeran"),
            Song("Rosalía", "Despechá", "Motomami +", "Rosalía"),
            Song("Måneskin", "Zitti e buoni", "Teatro d’ira: Vol. I", "Måneskin"),
            Song("東京事変", "群青日和", "教育", "東京事変"),
            Song("BTS", "봄날", "You Never Walk Alone", "방탄소년단"),
            Song("Кино", "Группа крови", "Группа крови", "Кино"),
            Song("周杰倫", "晴天", "葉惠美", "周杰倫"),
            Song("Guns N’ Roses", "Sweet Child o’ Mine", "Appetite for Destruction", "Guns N’ Roses"))) {
            val file = File(context.cacheDir, "t.mp3")
            Tags.write(plain, file, song, null)
            val uri = SongStore(context).save(file, "probe")
            val media = MediaMetadataRetriever().apply { setDataSource(context, uri) }
            val direct = listOf(2, 7, 1).map { media.extractMetadata(it) } // artist, title, album
            val library = context.contentResolver.query(uri, arrayOf(MediaStore.Audio.Media.ARTIST, MediaStore.Audio.Media.TITLE, MediaStore.Audio.Media.ALBUM), null, null, null)!!
                .use { it.moveToFirst(); (0..2).map(it::getString) }
            val good = listOf(song.artist, song.title)
            Log.i("PROBE", "${if (direct.take(2) == good) "ok " else "BAD"} ${if (library.take(2) == good) "ok " else "BAD"} $song direct=$direct library=$library")
            context.contentResolver.delete(uri, null, null)
        }
    }
}
