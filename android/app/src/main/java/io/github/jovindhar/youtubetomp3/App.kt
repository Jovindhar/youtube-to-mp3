package io.github.jovindhar.youtubetomp3

import android.app.Application

class App : Application() {
    val settings by lazy { Settings(this) }
    val queue by lazy { DownloadQueue(this, settings) }
}
