using System.ComponentModel;
using System.Diagnostics;
using YouTubeToMp3.Core;

namespace YouTubeToMp3;

internal sealed class MainForm : Form
{
    // More than a few at once makes YouTube more likely to refuse downloads.
    private const int MaxParallel = 3;

    // Results appear per batch, and starting Picard takes a while, so neither very small nor very large.
    private const int FixBatchSize = 10;

    private readonly AppFiles _files = new();
    private readonly Settings _settings;
    private readonly Dictionary<string, string> _history;
    private readonly ToolManager _tools;
    private readonly Downloader _downloader;
    private readonly SongFixer _fixer;
    private readonly CancellationTokenSource _closing = new();

    private CancellationTokenSource? _adding;
    private CancellationTokenSource? _fixing;
    private int _running;
    private bool _toolsChecked;
    private string _note = "";

    private readonly TextBox _links = new()
    {
        Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, WordWrap = false,
        Dock = DockStyle.Fill, MaxLength = 0,
    };
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly ComboBox _quality = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly CheckBox _cover = new() { Text = "Use the video picture if there is no album art", AutoSize = true };
    private readonly CheckBox _fixNames = new() { Text = "Fix names and add album art", AutoSize = true };
    private readonly Button _download = new() { Text = "Download MP3s", Font = new Font("Segoe UI", 9.75f, FontStyle.Bold) };
    private readonly Button _addMusic = new() { Text = "Fix music I already have…" };
    private readonly Button _cancel = new() { Text = "Cancel all", Enabled = false };
    private readonly Button _retry = new() { Text = "Retry failed", Enabled = false };
    private readonly Button _clear = new() { Text = "Clear finished", Enabled = false };
    private readonly BufferedListView _list = new();
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 14 };
    private readonly Label _status = new() { AutoSize = true, Text = "Ready" };
    private readonly Button _picard = new() { Text = "Open in Picard" };

    public MainForm(string[] music)
    {
        _settings = _files.LoadSettings();
        _history = _files.LoadHistory();
        _files.ClearWork();
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(1) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SongNamer/1.0");
        _tools = new ToolManager(_files.Tools, http);
        _downloader = new Downloader(_tools.YtDlp, _tools.Deno, _tools.FfmpegFolder, _files.Work);
        var pictures = new VideoPictures((text, ct) =>
            _tools.UseYtDlpAsync(() => _downloader.SearchAsync(text, ct), new Progress<string>(), ct), http);
        _fixer = new SongFixer(_tools.Picard, _files.Work, MusicBrainzSearch.Online(), async (song, file, ct) =>
            _settings.CoverArt ? await pictures.FindAsync(song, file, ct) : null);

        Text = "YouTube to MP3";
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Font;
        AutoScaleDimensions = new SizeF(7f, 15f);
        ClientSize = new Size(860, 660);
        MinimumSize = new Size(760, 540);
        StartPosition = FormStartPosition.CenterScreen;
        using (var icon = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico"))
            if (icon is not null) Icon = new Icon(icon);

        BuildLayout();
        LoadOptions();
        WireEvents();
        if (music.Length > 0) Shown += async (_, _) => await AddMusicAsync(music);
    }

    private void BuildLayout()
    {
        foreach (var button in (Button[])[_download, _addMusic, _cancel, _retry, _clear, _picard])
        {
            button.AutoSize = true;
            button.Padding = new Padding(8, 3, 8, 3);
        }

        var browse = new Button { Text = "Change…", AutoSize = true };
        browse.Click += (_, _) => ChooseFolder();
        var open = new Button { Text = "Open folder", AutoSize = true };
        open.Click += (_, _) => OpenFolder();

        var folderRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = Padding.Empty };
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _folder.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        folderRow.Controls.AddRange([Caption("Save to"), _folder, browse, open]);

        _quality.Items.AddRange(["128 kbps (small)", "192 kbps", "320 kbps (large)"]);

        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.ShowItemToolTips = true;
        _list.HideSelection = false;
        _list.Dock = DockStyle.Fill;
        _list.Columns.Add("Song", 480);
        _list.Columns.Add("Status", 300);
        _list.ContextMenuStrip = BuildMenu();

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Add(Control control, SizeType size = SizeType.AutoSize, float value = 0)
        {
            root.RowStyles.Add(new RowStyle(size, value));
            root.Controls.Add(control);
        }
        Add(Caption("Paste YouTube links here (videos or playlists), or drop music files and folders anywhere in this window."));
        Add(_links, SizeType.Percent, 30);
        Add(folderRow);
        Add(Row(Caption("Quality"), _quality, _cover, _fixNames));
        Add(Row(_download, _addMusic, _cancel, _retry, _clear));
        Add(_list, SizeType.Percent, 70);
        Add(_progress);
        Add(_status);
        Add(Row(_picard, Caption("Check or correct songs by hand. Select songs in the list to open only those.")));
        Controls.Add(root);
        ActiveControl = _links;
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        foreach (var control in controls)
        {
            control.Anchor = AnchorStyles.Left;
            if (control is CheckBox) control.Margin = new Padding(12, 3, 3, 3);
        }
        row.Controls.AddRange(controls);
        return row;
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        var play = menu.Items.Add("Play", null, (_, _) => { if (Selected().FirstOrDefault()?.File is { } f) OpenWithShell(f); });
        var fix = menu.Items.Add("Fix name and album art", null, (_, _) => FixAgain(Selected()));
        var picard = menu.Items.Add("Open in Picard", null, async (_, _) => await OpenInPicardAsync(Selected()));
        var retry = menu.Items.Add("Retry", null, (_, _) => Retry(Selected()));
        var copy = menu.Items.Add("Copy link", null, (_, _) =>
            Clipboard.SetText(string.Join(Environment.NewLine, Selected().Where(i => i.IsDownload).Select(i => i.Url))));
        var cancel = menu.Items.Add("Cancel", null, (_, _) => CancelItems(Selected()));
        menu.Opening += (_, e) =>
        {
            var items = Selected();
            e.Cancel = items.Count == 0;
            play.Enabled = items.Count == 1 && items[0].File is not null;
            fix.Enabled = picard.Enabled = items.Any(i => i.State == ItemState.Done);
            retry.Enabled = items.Any(CanRetry);
            copy.Enabled = items.Any(i => i.IsDownload);
            cancel.Enabled = items.Any(CanCancelAlone);
        };
        return menu;
    }

    private void LoadOptions()
    {
        _folder.Text = _settings.OutputFolder;
        _quality.SelectedIndex = _settings.Bitrate switch { 128 => 0, 320 => 2, _ => 1 };
        _cover.Checked = _settings.CoverArt;
        _fixNames.Checked = _settings.FixNames;
    }

    private void WireEvents()
    {
        _quality.SelectedIndexChanged += (_, _) => SaveOptions();
        _cover.CheckedChanged += (_, _) => SaveOptions();
        _fixNames.CheckedChanged += (_, _) => SaveOptions();
        _download.Click += async (_, _) => await AddLinksAsync();

        var choose = new ContextMenuStrip();
        choose.Items.Add("Choose songs…", null, async (_, _) => await ChooseMusicAsync(folder: false));
        choose.Items.Add("Choose a folder…", null, async (_, _) => await ChooseMusicAsync(folder: true));
        const string About = "Fixed copies are saved to the folder above, and your originals stay as they are.\n" +
            "Songs that are already in that folder are fixed there, and the old versions go to the Recycle Bin.";
        var tip = new ToolTip();
        tip.SetToolTip(_addMusic, About);
        _addMusic.Click += (_, _) =>
        {
            tip.SetToolTip(_addMusic, null); // it could cover the menu
            choose.Show(_addMusic, new Point(0, _addMusic.Height));
        };
        choose.Closed += (_, _) => tip.SetToolTip(_addMusic, About);

        _cancel.Click += (_, _) => CancelAll();
        _retry.Click += (_, _) => Retry(Items().Where(i => i.State != ItemState.Cancelled).ToList());
        _clear.Click += (_, _) => ClearFinished();
        _picard.Click += async (_, _) => await OpenInPicardAsync(Selected() is { Count: > 0 } selected ? selected : Items());
        _list.DoubleClick += (_, _) =>
        {
            if (Selected().FirstOrDefault() is not { } item) return;
            if (item.ErrorDetail is { } error) MessageBox.Show(this, error, item.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            else if (item.File is { } file) OpenWithShell(file);
        };
        _list.ClientSizeChanged += (_, _) => FitColumns();
        Shown += (_, _) => FitColumns();

        foreach (var target in (Control[])[this, _links, _list])
        {
            target.AllowDrop = true;
            target.DragEnter += (_, e) =>
            {
                if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy;
            };
            target.DragDrop += async (_, e) =>
            {
                if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) await AddMusicAsync(paths);
            };
        }
    }

    private void SaveOptions()
    {
        _settings.Bitrate = _quality.SelectedIndex switch { 0 => 128, 2 => 320, _ => 192 };
        _settings.CoverArt = _cover.Checked;
        _settings.FixNames = _fixNames.Checked;
        TrySave(() => _files.SaveSettings(_settings));
    }

    private void FitColumns()
    {
        var width = _list.ClientSize.Width;
        _list.Columns[1].Width = Math.Max(200, width * 2 / 5);
        _list.Columns[0].Width = Math.Max(100, width - _list.Columns[1].Width);
    }

    // ---- Adding links ----

    private async Task AddLinksAsync()
    {
        var parsed = LinkParser.Parse(_links.Text);
        if (parsed.Links.Count == 0)
        {
            _status.Text = _links.Text.Trim() == "" ? "Paste some YouTube links first." : "No YouTube links were found in that text.";
            return;
        }

        _download.Enabled = false;
        _cancel.Enabled = true;
        _adding = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        var failedPlaylists = new List<string>();
        try
        {
            if (!await PrepareToolsAsync(_adding.Token)) return;

            // The links are being used now, so new ones can be pasted while these download.
            _links.Clear();
            var added = 0;
            var duplicates = parsed.Duplicates;
            foreach (var link in parsed.Links)
            {
                if (link.Kind == LinkKind.Video)
                {
                    if (AddItem(SongItem.ForVideo(link.Id, link.Url, link.Url))) added++;
                    else duplicates++;
                    continue;
                }
                _status.Text = "Reading playlist…";
                try
                {
                    foreach (var entry in await _downloader.ListPlaylistAsync(link.Url, _adding.Token))
                        if (AddItem(SongItem.ForVideo(entry.Id, new YouTubeLink(LinkKind.Video, entry.Id).Url, entry.Title))) added++;
                        else duplicates++;
                }
                catch (DownloadException) { failedPlaylists.Add(link.Url); }
            }

            var notes = new List<string>();
            if (duplicates > 0) notes.Add($"{duplicates} already in the list");
            if (parsed.Unrecognised.Count > 0) notes.Add($"{parsed.Unrecognised.Count} not a YouTube video or playlist");
            if (failedPlaylists.Count > 0) notes.Add($"{failedPlaylists.Count} playlist(s) could not be read");
            _note = notes.Count > 0 ? $".  Added {added}, skipped {string.Join(", ", notes)}." : "";

            // Leave anything that was not used in the box, so nothing pasted is silently lost.
            var leftover = parsed.Unrecognised.Concat(failedPlaylists).ToList();
            if (leftover.Count > 0) _links.Text = string.Join(Environment.NewLine, leftover);
        }
        catch (OperationCanceledException)
        {
            if (!_closing.IsCancellationRequested) _status.Text = "Cancelled.";
        }
        catch (Exception e) when (e is Win32Exception or IOException)
        {
            ShowProblem("The downloader could not be started. Your antivirus may be blocking it.", e);
        }
        finally
        {
            _adding.Dispose();
            _adding = null;
            if (!IsDisposed)
            {
                _download.Enabled = true;
                Pump();
            }
        }
    }

    private bool AddItem(SongItem item)
    {
        if (Items().Any(i => i.Id == item.Id)) return false;
        _list.Items.Add(item);
        return true;
    }

    private async Task<bool> PrepareToolsAsync(CancellationToken ct)
    {
        if (_toolsChecked && _tools.Ready) return true;
        // Replacing the downloader while it is running would fail, so only check when idle.
        if (_running > 0) return true;

        if (!_tools.Ready) _status.Text = "First-time setup…";
        try
        {
            await _tools.EnsureAsync(new Progress<string>(text => { if (_adding is not null) _status.Text = text; }), ct);
            _toolsChecked = true;
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (IsSetupProblem(e))
        {
            ShowProblem("Setup could not finish. Check your internet connection and try again. It continues where it stopped.", e);
            return false;
        }
    }

    private static bool IsSetupProblem(Exception e) =>
        e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException;

    // ---- Adding music from this PC ----

    private async Task ChooseMusicAsync(bool folder)
    {
        if (folder)
        {
            using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "Choose a folder of music to fix" };
            if (dialog.ShowDialog(this) == DialogResult.OK) await AddMusicAsync([dialog.SelectedPath]);
        }
        else
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Choose songs to fix", Multiselect = true, Filter = $"Music|{SongFiles.DialogPattern}",
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) await AddMusicAsync(dialog.FileNames);
        }
    }

    private async Task AddMusicAsync(IReadOnlyList<string> paths)
    {
        _status.Text = "Looking for music…";
        var found = await Task.Run(() => SongFiles.Find(paths));
        if (IsDisposed) return;

        var listed = Items().Select(i => i.File ?? i.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = found.Where(file => !listed.Contains(file)).Select(SongItem.ForFile).ToArray();
        foreach (var item in items)
            if (_history.TryGetValue(item.Id, out var saved) && File.Exists(saved))
                item.Set(ItemState.Done, "Already fixed", 100, saved);
        _list.BeginUpdate();
        _list.Items.AddRange(items);
        _list.EndUpdate();

        UpdateSummary();
        if (found.Count == 0) _status.Text = "No music was found there.";
        await FixWaitingAsync();
    }

    // ---- Downloading ----

    private List<SongItem> Items() => [.. _list.Items.Cast<SongItem>()];
    private List<SongItem> Selected() => [.. _list.SelectedItems.Cast<SongItem>()];

    /// <summary>Starts waiting downloads while there is room, then refreshes the summary.</summary>
    private void Pump()
    {
        foreach (var item in Items().Where(i => i.State == ItemState.Waiting))
        {
            if (_running >= MaxParallel) break;
            _ = DownloadAsync(item);
        }
        UpdateSummary();
    }

    private async Task DownloadAsync(SongItem item)
    {
        _running++;
        item.Cancel = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        item.Set(ItemState.Downloading, "Starting…");
        var folder = _settings.OutputFolder;
        try
        {
            if (_history.TryGetValue(item.Id, out var saved) && File.Exists(saved) && SongFiles.IsInside(saved, folder))
            {
                Downloaded(item, saved, "Already downloaded");
                return;
            }

            var progress = new Progress<DownloadUpdate>(update =>
            {
                if (item.State != ItemState.Downloading) return; // a late report after the download ended
                if (update.Title is { } title) item.SetTitle(title);
                if (update.Percent is { } percent)
                {
                    item.Set(ItemState.Downloading, update.Converting ? "Converting to MP3…" : $"Downloading {percent:0}%", percent * 0.8);
                    UpdateProgressBar();
                }
            });
            var file = await _downloader.DownloadAsync(item.Url!, folder, _settings.Bitrate, _settings.CoverArt, progress, item.Cancel.Token);
            Remember(item, file);
            Downloaded(item, file, "Done");
        }
        catch (OperationCanceledException) { item.Set(ItemState.Cancelled, "Cancelled"); }
        catch (DownloadException e) { item.Set(ItemState.Failed, e.Message, error: e.Detail); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            item.Set(ItemState.Failed, "Could not save the file", error: e.Message);
        }
        finally
        {
            item.Cancel.Dispose();
            item.Cancel = null;
            _running--;
        }

        if (_closing.IsCancellationRequested) return;
        Pump();
        await FixWaitingAsync();
    }

    private void Downloaded(SongItem item, string file, string status)
    {
        var fixedBefore = _history.ContainsKey(file);
        if (_settings.FixNames && !fixedBefore) item.Set(ItemState.WaitingForFix, "Saved. Name and album art are next", 80, file);
        else item.Set(ItemState.Done, status, 100, file);
    }

    private void Remember(SongItem item, string file)
    {
        _history[item.Id] = file;
        TrySave(() => _files.SaveHistory(_history));
    }

    // ---- Names and album art ----

    /// <summary>Fixes everything that is waiting for it, one batch after another.</summary>
    private async Task FixWaitingAsync()
    {
        if (_fixing is not null) return; // the loop below picks up new songs by itself
        _fixing = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        try
        {
            while (Items().Where(i => i.State == ItemState.WaitingForFix).Take(FixBatchSize).ToList() is { Count: > 0 } batch)
            {
                await FixAsync(batch, _fixing.Token);
                if (_closing.IsCancellationRequested) return;
                UpdateSummary();
            }
        }
        finally
        {
            _fixing.Dispose();
            _fixing = null;
        }
        UpdateSummary();
    }

    private async Task FixAsync(List<SongItem> batch, CancellationToken ct)
    {
        try
        {
            await _tools.EnsurePicardAsync(new Progress<string>(text => { if (_fixing is not null) _status.Text = text; }), ct);
            // Some may have been cancelled during that download.
            batch.RemoveAll(i => i.State != ItemState.WaitingForFix);
            foreach (var item in batch) item.Set(ItemState.Fixing, "Finding its name and album art…", item.IsDownload ? 90 : 50);
            UpdateSummary();

            var songs = batch.Select(i => new SongToFix(i.File!, i.IsDownload ? File.Delete : MoveToRecycleBin)).ToList();
            await _fixer.FixAsync(songs, _settings.OutputFolder, (index, result) =>
            {
                ShowResult(batch[index], result);
                TrySave(() => _files.SaveHistory(_history));
                UpdateSummary();
            }, ct);
            // When none of several songs got through, neither will the ones after them.
            if (batch.Count > 1 && batch.All(i => i.ErrorDetail is not null)) FailWaiting(batch[0].ErrorDetail!);
        }
        catch (OperationCanceledException)
        {
            foreach (var item in batch.Where(i => !i.Finished)) StopFixing(item);
        }
        catch (Exception e) when (IsSetupProblem(e) || e is Win32Exception) { FailWaiting(e.Message); }
    }

    private void FailWaiting(string error)
    {
        foreach (var item in Items().Where(i => i.State is ItemState.WaitingForFix or ItemState.Fixing))
            ShowResult(item, new FixResult(FixOutcome.Failed, item.File!, Error: error));
    }

    private void ShowResult(SongItem item, FixResult result)
    {
        switch (result.Outcome)
        {
            case FixOutcome.Fixed:
                _history[item.Id] = result.File;
                _history[result.File] = result.File; // so that adding the folder later skips it
                item.Set(ItemState.Done, result.HasArt ? "Done" : "Done, but no album art was found", 100, result.File);
                break;
            case FixOutcome.NotRecognised when result.HasNewArt:
                _history[item.Id] = result.File;
                _history[result.File] = result.File;
                item.Set(ItemState.Done, "Not recognised, but got the picture of its video", 100, result.File, notRecognised: true);
                break;
            case FixOutcome.NotRecognised:
                item.Set(ItemState.Done, item.IsDownload ? "Saved, but the song was not recognised" : "Not recognised, so left as it was",
                    100, notRecognised: true);
                break;
            case FixOutcome.Failed when item.IsDownload:
                item.Set(ItemState.Done, "Saved, but its name could not be checked", 100, error: result.Error);
                break;
            default:
                item.Set(ItemState.Failed, "Could not be fixed. Double-click for details", error: result.Error);
                break;
        }
    }

    private static void StopFixing(SongItem item)
    {
        if (item.IsDownload) item.Set(ItemState.Done, "Saved. Name and album art were not checked", 100);
        else item.Set(ItemState.Cancelled, "Cancelled");
    }

    private void FixAgain(IReadOnlyList<SongItem> items)
    {
        foreach (var item in items.Where(i => i.State == ItemState.Done && File.Exists(i.File)))
            item.Set(ItemState.WaitingForFix, "Waiting", item.IsDownload ? 80 : 0);
        _ = FixWaitingAsync();
    }

    private static void MoveToRecycleBin(string file) => Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file,
        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);

    // ---- Retrying, cancelling and clearing ----

    private static bool CanRetry(SongItem item) => item.State is ItemState.Failed or ItemState.Cancelled || item.NotChecked;

    private void Retry(IReadOnlyList<SongItem> items)
    {
        foreach (var item in items.Where(CanRetry))
            if (item.File is null) item.Set(ItemState.Waiting, "Waiting");
            else item.Set(ItemState.WaitingForFix, "Waiting", item.IsDownload ? 80 : 0);
        Pump();
        _ = FixWaitingAsync();
    }

    // Songs being fixed go through Picard together, so one of them cannot be stopped by itself.
    private static bool CanCancelAlone(SongItem item) =>
        item.State is ItemState.Waiting or ItemState.Downloading or ItemState.WaitingForFix;

    private void CancelAll()
    {
        _adding?.Cancel();
        CancelItems(Items());
        _fixing?.Cancel();
    }

    private void CancelItems(IReadOnlyList<SongItem> items)
    {
        // Waiting items first, otherwise a cancelled download would let the next one start.
        foreach (var item in items.Where(i => i.State == ItemState.Waiting)) item.Set(ItemState.Cancelled, "Cancelled");
        foreach (var item in items.Where(i => i.State == ItemState.WaitingForFix)) StopFixing(item);
        foreach (var item in items) item.Cancel?.Cancel();
        UpdateSummary();
    }

    private void ClearFinished()
    {
        _list.BeginUpdate();
        foreach (var item in Items().Where(i => i.State is ItemState.Done or ItemState.Cancelled)) item.Remove();
        _list.EndUpdate();
        _note = "";
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var items = Items();
        int Count(ItemState state) => items.Count(i => i.State == state);
        var (done, failed) = (Count(ItemState.Done), Count(ItemState.Failed));
        var notRecognised = items.Count(i => i.NotRecognised);
        var notChecked = items.Count(i => i.NotChecked);
        var active = items.Any(i => !i.Finished);

        if (items.Count > 0)
            _status.Text = $"{(active ? "" : "Finished: ")}{done} of {items.Count} done"
                           + (notRecognised > 0 ? $", {notRecognised} not recognised" : "")
                           + (notChecked > 0 ? $", {notChecked} without a name check" : "")
                           + (failed > 0 ? $", {failed} failed" : "") + _note;
        else if (_adding is null) _status.Text = "Ready" + _note;
        _cancel.Enabled = active || _adding is not null;
        _retry.Enabled = failed + notChecked > 0;
        _clear.Enabled = done > 0 || Count(ItemState.Cancelled) > 0;
        UpdateProgressBar();
    }

    private void UpdateProgressBar()
    {
        var items = Items();
        _progress.Value = items.Count == 0 ? 0
            : (int)Math.Clamp(items.Average(i => i.Finished ? 100 : i.Percent), 0, 100);
    }

    // ---- Picard's own window ----

    private async Task OpenInPicardAsync(IReadOnlyList<SongItem> items)
    {
        var files = items.Where(i => i.State == ItemState.Done && File.Exists(i.File)).Select(i => i.File!).ToList();
        if (files.Count == 0)
        {
            _status.Text = "There are no finished songs to open in Picard yet.";
            return;
        }
        _picard.Enabled = false;
        try
        {
            var installed = ToolManager.SystemRunsPicard3 ? PicardWindow.FindInstalled() : null;
            if (installed is null) await _tools.EnsurePicardAsync(new Progress<string>(text => _status.Text = text), _closing.Token);
            _status.Text = "Opening Picard. This can take a few seconds…";
            await PicardWindow.OpenAsync(installed ?? _tools.Picard, installed is null ? _tools.PicardSettings : null, files, _closing.Token);
            UpdateSummary();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (IsSetupProblem(e) || e is Win32Exception) { ShowProblem("Picard could not be opened.", e); }
        finally { if (!IsDisposed) _picard.Enabled = true; }
    }

    // ---- Folders, dialogs and closing ----

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { InitialDirectory = _settings.OutputFolder, UseDescriptionForTitle = true, Description = "Save songs to" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _settings.OutputFolder = dialog.SelectedPath;
        _folder.Text = dialog.SelectedPath;
        SaveOptions();
    }

    private void OpenFolder()
    {
        try { Directory.CreateDirectory(_settings.OutputFolder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowProblem("That folder can't be opened. Choose another one.", e);
            return;
        }
        OpenWithShell(_settings.OutputFolder);
    }

    private void OpenWithShell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or IOException) { ShowProblem("That could not be opened.", e); }
    }

    private void ShowProblem(string message, Exception e)
    {
        if (IsDisposed) return;
        _status.Text = message;
        MessageBox.Show(this, $"{message}\n\n{e.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private static void TrySave(Action save)
    {
        // Losing a preference is better than interrupting downloads over it.
        try { save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && Items().Any(i => !i.Finished)
            && MessageBox.Show(this, "Some songs aren't finished yet. Stop and close?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            e.Cancel = true;
        else
            _closing.Cancel();
        base.OnFormClosing(e);
    }

    private sealed class BufferedListView : ListView
    {
        public BufferedListView() => DoubleBuffered = true;
    }
}
