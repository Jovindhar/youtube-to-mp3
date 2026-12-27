package io.github.jovindhar.youtubetomp3

import android.content.Context
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow

data class Options(val bitrate: Int = 192, val fixNames: Boolean = true, val videoPicture: Boolean = true)

class Settings(context: Context) {
    private val saved = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
    private val current = MutableStateFlow(Options().let {
        Options(saved.getInt("bitrate", it.bitrate), saved.getBoolean("fixNames", it.fixNames), saved.getBoolean("videoPicture", it.videoPicture))
    })
    val options = current.asStateFlow()

    fun set(options: Options) {
        current.value = options
        saved.edit {
            putInt("bitrate", options.bitrate)
            putBoolean("fixNames", options.fixNames)
            putBoolean("videoPicture", options.videoPicture)
        }
    }
}
