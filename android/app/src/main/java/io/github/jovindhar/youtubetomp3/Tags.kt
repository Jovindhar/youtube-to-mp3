package io.github.jovindhar.youtubetomp3

import com.mpatric.mp3agic.ID3v23Tag
import com.mpatric.mp3agic.Mp3File
import java.io.File

object Tags {
    /** Writes a copy of the MP3 with only these tags and this JPEG or PNG picture. */
    fun write(from: File, to: File, song: Song, picture: ByteArray?) {
        val mp3 = Mp3File(from)
        mp3.removeId3v1Tag()
        mp3.removeCustomTag()
        mp3.id3v2Tag = ID3v23Tag().apply {
            artist = song.artist
            title = song.title
            if (song.album != "") album = song.album
            if (song.albumArtist != "") albumArtist = song.albumArtist
            if (song.year != "") year = song.year
            if (song.track != "") track = song.track
            if (picture != null) setAlbumImage(picture, if (isPng(picture)) "image/png" else "image/jpeg")
        }
        mp3.save(to.path)
    }

    private fun isPng(picture: ByteArray) = picture.size > 4 && picture[1] == 'P'.code.toByte() && picture[2] == 'N'.code.toByte()
}
