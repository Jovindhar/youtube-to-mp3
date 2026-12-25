package io.github.jovindhar.youtubetomp3

import android.app.ForegroundServiceStartNotAllowedException
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.PowerManager
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.conflate
import kotlinx.coroutines.launch

/** Keeps the app going while it is not on the screen, and shows the progress as a notification. The work itself is in [DownloadQueue]. */
class DownloadService : Service() {
    private val scope = CoroutineScope(Dispatchers.Main.immediate)
    private val queue get() = (application as App).queue
    private val notifications get() = getSystemService(NotificationManager::class.java)
    private lateinit var awake: PowerManager.WakeLock
    private var watching: Job? = null

    override fun onBind(intent: Intent?) = null

    override fun onCreate() {
        notifications.createNotificationChannel(
            NotificationChannel(CHANNEL, "Downloads", NotificationManager.IMPORTANCE_LOW))
        awake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "YouTubeToMP3:downloads")
        awake.acquire(MAX_HOURS * 60 * 60 * 1000L)
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == CANCEL) queue.cancelAll()
        startForeground(PROGRESS, progress(), ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC)
        watching?.cancel()
        watching = scope.launch {
            combine(queue.items, queue.preparing) { _, _ -> }.conflate().collect {
                if (queue.active) {
                    notifications.notify(PROGRESS, progress())
                    delay(1000) // Android ignores updates that come faster
                } else {
                    stopForeground(STOP_FOREGROUND_REMOVE)
                    if (!MainActivity.visible) notifications.notify(RESULT, result())
                    stopSelf(startId)
                }
            }
        }
        return START_NOT_STICKY
    }

    /** Android allows downloads in the background for six hours a day. */
    override fun onTimeout(startId: Int, fgsType: Int) = stopSelf()

    override fun onDestroy() {
        scope.cancel()
        if (awake.isHeld) awake.release()
    }

    private fun progress(): Notification {
        val items = queue.items.value
        val done = items.count { it.state.finished }
        val cancel = PendingIntent.getService(this, 1, Intent(this, javaClass).setAction(CANCEL), PendingIntent.FLAG_IMMUTABLE)
        return notification(queue.preparing.value ?: "$done of ${items.size} finished")
            .setContentText(items.firstOrNull { it.state == State.Downloading || it.state == State.Naming }?.title)
            .setProgress(items.size, done, items.isEmpty() || queue.preparing.value != null)
            .setOngoing(true)
            .setForegroundServiceBehavior31()
            .addAction(Notification.Action.Builder(null, "Cancel all", cancel).build())
            .build()
    }

    private fun result(): Notification {
        val items = queue.items.value
        val saved = items.count { it.state == State.Done }
        val failed = items.count { it.state == State.Failed }
        return notification((if (saved == 1) "1 song saved" else "$saved songs saved") + if (failed > 0) ", $failed failed" else "")
            .setAutoCancel(true).build()
    }

    private fun notification(title: String) = Notification.Builder(this, CHANNEL)
        .setSmallIcon(R.drawable.ic_notification)
        .setColor(getColor(R.color.red))
        .setContentTitle(title)
        .setOnlyAlertOnce(true)
        .setContentIntent(PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE))

    // Otherwise newer versions of Android wait ten seconds before they show it.
    private fun Notification.Builder.setForegroundServiceBehavior31() = apply {
        if (Build.VERSION.SDK_INT >= 31) setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE)
    }

    companion object {
        private const val CHANNEL = "downloads"
        private const val CANCEL = "cancel"
        private const val PROGRESS = 1
        private const val RESULT = 2
        private const val MAX_HOURS = 6

        fun start(context: Context) {
            try {
                context.startForegroundService(Intent(context, DownloadService::class.java))
            } catch (e: IllegalStateException) {
                // The six hours are used up. Downloads then only continue while the app is on the screen.
                if (Build.VERSION.SDK_INT < 31 || e !is ForegroundServiceStartNotAllowedException) throw e
            }
        }
    }
}
