package io.github.jovindhar.youtubetomp3

import android.content.ActivityNotFoundException
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.widget.Toast
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle

@Composable
fun AppTheme(content: @Composable () -> Unit) {
    val dark = isSystemInDarkTheme()
    val context = LocalContext.current
    val colors = when {
        Build.VERSION.SDK_INT >= 31 -> if (dark) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)
        dark -> darkColorScheme(primary = Color(0xFFFFB4AB), onPrimary = Color(0xFF690005))
        else -> lightColorScheme(primary = Color(0xFFB71C1C))
    }
    MaterialTheme(colors, content = content)
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun MainScreen(queue: DownloadQueue, settings: Settings, onDownload: () -> Unit) {
    val items by queue.items.collectAsStateWithLifecycle()
    val preparing by queue.preparing.collectAsStateWithLifecycle()
    val note by queue.note.collectAsStateWithLifecycle()
    val links by queue.links.collectAsStateWithLifecycle()
    var showOptions by rememberSaveable { mutableStateOf(false) }
    var details by remember { mutableStateOf<Item?>(null) }
    val context = LocalContext.current
    val focus = LocalFocusManager.current

    Scaffold(topBar = {
        TopAppBar(
            title = { Text("YouTube to MP3") },
            actions = { TextButton(onClick = { showOptions = true }) { Text("Options") } })
    }) { padding ->
        LazyColumn(Modifier.fillMaxSize().padding(padding).imePadding()) {
            item(key = "top") {
                Column(Modifier.padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(
                        value = links,
                        onValueChange = { queue.links.value = it },
                        modifier = Modifier.fillMaxWidth(),
                        label = { Text("YouTube links, videos or playlists") },
                        minLines = 4,
                        maxLines = 8)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedButton(onClick = { clipboardText(context)?.let(queue::paste) }) { Text("Paste") }
                        Button(
                            onClick = { focus.clearFocus(); onDownload() },
                            modifier = Modifier.weight(1f),
                            enabled = preparing == null) { Text("Download MP3s") }
                    }
                    Text(
                        listOfNotNull(preparing ?: summary(items), note).joinToString("\n"),
                        style = MaterialTheme.typography.bodyMedium)
                    if (preparing != null) LinearProgressIndicator(Modifier.fillMaxWidth())
                    ListButtons(queue, items, preparing != null)
                }
            }
            items(items, key = { it.id }) { item ->
                HorizontalDivider()
                SongRow(item,
                    onOpen = {
                        if (item.song != null && item.detail == null) play(context, item.song)
                        else if (item.detail != null) details = item
                    },
                    onCancel = { queue.cancel(item.id) },
                    onRetry = { queue.retry { it.id == item.id } },
                    onPlay = { item.song?.let { play(context, it) } })
            }
        }
    }

    if (showOptions) OptionsDialog(settings) { showOptions = false }
    details?.let { item ->
        AlertDialog(
            onDismissRequest = { details = null },
            confirmButton = { TextButton(onClick = { details = null }) { Text("Close") } },
            title = { Text(item.status) },
            text = { SelectionContainer { Text(item.detail.orEmpty(), Modifier.verticalScroll(rememberScrollState())) } })
    }
}

private fun summary(items: List<Item>): String {
    if (items.isEmpty()) return "Songs are saved in ${SongStore.FOLDER}."
    fun count(state: State) = items.count { it.state == state }
    val unnamed = items.count { it.state == State.Done && !it.named }
    return (if (items.all { it.state.finished }) "Finished: " else "") + "${count(State.Done)} of ${items.size} done" +
        (if (unnamed > 0) ", $unnamed with the video's own name" else "") +
        (if (count(State.Failed) > 0) ", ${count(State.Failed)} failed" else "") + ". Saved in ${SongStore.FOLDER}."
}

@Composable
private fun ListButtons(queue: DownloadQueue, items: List<Item>, preparing: Boolean) {
    val failed = items.any { it.state == State.Failed }
    Row {
        if (preparing || items.any { !it.state.finished }) TextButton(onClick = queue::cancelAll) { Text("Cancel all") }
        if (failed && !preparing) TextButton(onClick = { queue.retry() }) { Text("Retry failed") }
        if (items.any { it.state == State.Done || it.state == State.Cancelled })
            TextButton(onClick = queue::clearFinished) { Text("Clear finished") }
    }
}

@Composable
private fun SongRow(item: Item, onOpen: () -> Unit, onCancel: () -> Unit, onRetry: () -> Unit, onPlay: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().clickable(enabled = item.song != null || item.detail != null, onClick = onOpen)
            .padding(start = 16.dp, end = 4.dp, top = 8.dp, bottom = 8.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f), Arrangement.spacedBy(4.dp)) {
            Text(item.title, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Text(
                item.status,
                style = MaterialTheme.typography.bodySmall,
                color = if (item.state == State.Failed) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.onSurfaceVariant)
            if (item.percent != null) LinearProgressIndicator({ item.percent / 100f }, Modifier.fillMaxWidth())
        }
        when (item.state) {
            State.Done -> TextButton(onPlay) { Text("Play") }
            State.Failed, State.Cancelled -> TextButton(onRetry) { Text("Retry") }
            else -> TextButton(onCancel) { Text("Cancel") }
        }
    }
}

@Composable
private fun OptionsDialog(settings: Settings, onClose: () -> Unit) {
    val options by settings.options.collectAsStateWithLifecycle()
    AlertDialog(
        onDismissRequest = onClose,
        confirmButton = { TextButton(onClose) { Text("Done") } },
        title = { Text("Options") },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState())) {
                Text("Quality", style = MaterialTheme.typography.titleSmall)
                for ((bitrate, name) in listOf(128 to "128 kbps (small)", 192 to "192 kbps", 320 to "320 kbps (large)")) {
                    Row(
                        Modifier.fillMaxWidth()
                            .selectable(options.bitrate == bitrate, role = Role.RadioButton) { settings.set(options.copy(bitrate = bitrate)) }
                            .padding(vertical = 12.dp),
                        Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
                        RadioButton(options.bitrate == bitrate, onClick = null)
                        Text(name)
                    }
                }
                HorizontalDivider()
                Choice("Fix names and add album art", options.fixNames) { settings.set(options.copy(fixNames = it)) }
                Choice("Use the video picture when there is no album art", options.videoPicture) { settings.set(options.copy(videoPicture = it)) }
            }
        })
}

@Composable
private fun Choice(text: String, on: Boolean, onChange: (Boolean) -> Unit) {
    Row(
        Modifier.fillMaxWidth().toggleable(on, role = Role.Switch, onValueChange = onChange).padding(vertical = 12.dp),
        Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
        Text(text, Modifier.weight(1f))
        Switch(on, onCheckedChange = null)
    }
}

private fun clipboardText(context: Context): String? =
    context.getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }
        ?.getItemAt(0)?.coerceToText(context)?.toString()?.takeIf { it.isNotBlank() }

private fun play(context: Context, song: Uri) {
    val intent = Intent(Intent.ACTION_VIEW).setDataAndType(song, "audio/mpeg").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
    try {
        context.startActivity(intent)
    } catch (_: ActivityNotFoundException) {
        Toast.makeText(context, "There is no app on this phone that plays music.", Toast.LENGTH_LONG).show()
    }
}
