package io.github.jovindhar.youtubetomp3

import java.io.ByteArrayOutputStream
import java.io.DataOutputStream
import java.io.File
import java.io.InputStream

/** Writes ID3 tags of version 2.3, which every player understands. */
object Tags {
    private const val HEADER = 10
    private const val UTF_16: Byte = 1
    private const val FRONT_COVER = 3

    /** Writes a copy of the MP3 with only these tags and this JPEG or PNG picture. */
    fun write(from: File, to: File, song: Song, picture: ByteArray?) {
        val frames = ByteArrayOutputStream()
        for ((name, text) in listOf(
            "TIT2" to song.title, "TPE1" to song.artist, "TALB" to song.album,
            "TPE2" to song.albumArtist, "TYER" to song.year, "TRCK" to song.track))
            if (text != "") frames.frame(name, byteArrayOf(UTF_16) + utf16(text))
        if (picture != null) {
            val type = if (isPng(picture)) "image/png" else "image/jpeg"
            frames.frame("APIC", byteArrayOf(0) + type.toByteArray() + byteArrayOf(0, FRONT_COVER.toByte(), 0) + picture)
        }

        from.inputStream().buffered().use { sound ->
            skipTag(sound)
            to.outputStream().use { out ->
                out.write("ID3".toByteArray() + byteArrayOf(3, 0, 0) + sevenBitSize(frames.size()))
                frames.writeTo(out)
                sound.copyTo(out)
            }
        }
    }

    private fun ByteArrayOutputStream.frame(name: String, content: ByteArray) = DataOutputStream(this).run {
        writeBytes(name)
        writeInt(content.size)
        writeShort(0)
        write(content)
    }

    // The two bytes in front tell the order of the ones after them.
    private fun utf16(text: String) = byteArrayOf(-1, -2) + text.toByteArray(Charsets.UTF_16LE)

    private fun sevenBitSize(size: Int) = ByteArray(4) { (size shr (21 - 7 * it) and 0x7F).toByte() }

    /** Moves on to the sound, past the tag that FFmpeg wrote. */
    private fun skipTag(input: InputStream) {
        input.mark(HEADER)
        val header = ByteArray(HEADER)
        var read = 0
        while (read < HEADER) read += input.read(header, read, HEADER - read).also { if (it < 0) return input.reset() }
        if (String(header, 0, 3, Charsets.ISO_8859_1) != "ID3") return input.reset()
        var left = (6..9).fold(0L) { size, i -> size shl 7 or header[i].toLong() }
        while (left > 0) left -= input.skip(left).also { if (it <= 0) return }
    }

    private fun isPng(picture: ByteArray) = picture.size > 4 && picture[1] == 'P'.code.toByte() && picture[2] == 'N'.code.toByte()
}
