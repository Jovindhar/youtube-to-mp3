using System.Diagnostics;
using YouTubeToMp3.Core;

namespace YouTubeToMp3;

internal sealed class MainForm : Form
{
    // More than a few at once makes YouTube more likely to refuse downloads.
    private const int MaxParallel = 3;

    private readonly AppFiles _files = new();
    private readonly Settings _settings;
    private readonly Dictionary<string, string> _history;
    private readonly ToolManager _tools;
    private readonly Downloader _downloader;
    private readonly CancellationTokenSource _closing = new();

    private CancellationTokenSource? _adding;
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
    private readonly CheckBox _cover = new() { Text = "Add cover art", AutoSize = true };
    private readonly Button _download = new() { Text = "Download MP3s", Font = new Font("Segoe UI", 9.75f, FontStyle.Bold) };
    private readonly Button _cancel = new() { Text = "Cancel all", Enabled = false };
    private readonly Button _retry = new() { Text = "Retry failed", Enabled = false };
    private readonly Button _clear = new() { Text = "Clear finished", Enabled = false };
    private readonly BufferedListView _list = new();
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 14 };
    private readonly Label _status = new() { AutoSize = true, Text = "Ready" };
    private readonly Button _picard = new() { Text = "Open in Picard" };
    private readonly CheckBox _picardAuto = new() { Text = "Open in Picard when downloads finish", AutoSize = true };
    private readonly CheckBox _picardScan = new() { Text = "Have Picard identify songs by sound", AutoSize = true };

    public MainForm()
    {
        _settings = _files.LoadSettings();
        _history = _files.LoadHistory();
        _files.ClearWork();
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("YouTubeToMP3/1.0");
        _tools = new ToolManager(_files.Tools, http);
        _downloader = new Downloader(_tools.YtDlp, _tools.Deno, _tools.FfmpegFolder, _files.Work);

        Text = "YouTube to MP3";
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Font;
        AutoScaleDimensions = new SizeF(7f, 15f);
        ClientSize = new Size(820, 640);
        MinimumSize = new Size(700, 520);
        StartPosition = FormStartPosition.CenterScreen;
        using (var icon = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico"))
            if (icon is not null) Icon = new Icon(icon);

        BuildLayout();
        LoadOptions();
        WireEvents();
    }

    private void BuildLayout()
    {
        foreach (var button in (Button[])[_download, _cancel, _retry, _clear, _picard])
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
        _list.Columns.Add("Title", 480);
        _list.Columns.Add("Status", 300);
        _list.ContextMenuStrip = BuildMenu();

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Add(Control control, SizeType size = SizeType.AutoSize, float value = 0)
        {
            root.RowStyles.Add(new RowStyle(size, value));
            root.Controls.Add(control);
        }
        Add(Caption("Paste YouTube links here. Videos and playlists both work, as many as you like."));
        Add(_links, SizeType.Percent, 32);
        Add(folderRow);
        Add(Row(Caption("Quality"), _quality, _cover));
        Add(Row(_download, _cancel, _retry, _clear));
        Add(_list, SizeType.Percent, 68);
        Add(_progress);
        Add(_status);
        Add(Row(_picard, _picardAuto, _picardScan));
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
        var picard = menu.Items.Add("Open in Picard", null, async (_, _) => await SendToPicardAsync(Selected(), true));
        var retry = menu.Items.Add("Retry", null, async (_, _) => await RetryAsync(Selected()));
        var copy = menu.Items.Add("Copy link", null, (_, _) =>
            Clipboard.SetText(string.Join(Environment.NewLine, Selected().Select(i => i.Url))));
        var cancel = menu.Items.Add("Cancel", null, (_, _) => CancelItems(Selected()));
        menu.Opening += (_, e) =>
        {
            var items = Selected();
            e.Cancel = items.Count == 0;
            play.Enabled = items.Count == 1 && items[0].State == ItemState.Done;
            picard.Enabled = items.Any(i => i.State == ItemState.Done);
            retry.Enabled = items.Any(i => i.State is ItemState.Failed or ItemState.Cancelled);
            copy.Enabled = items.Count > 0;
            cancel.Enabled = items.Any(i => !i.Finished);
        };
        return menu;
    }

    private void LoadOptions()
    {
        _folder.Text = _settings.OutputFolder;
        _quality.SelectedIndex = _settings.Bitrate switch { 128 => 0, 320 => 2, _ => 1 };
        _cover.Checked = _settings.CoverArt;
        _picardAuto.Checked = _settings.SendToPicard;
        _picardScan.Checked = _settings.PicardScan;
    }

    private void WireEvents()
    {
        _quality.SelectedIndexChanged += (_, _) => SaveOptions();
        _cover.CheckedChanged += (_, _) => SaveOptions();
        _picardScan.CheckedChanged += (_, _) => SaveOptions();
        _picardAuto.CheckedChanged += (_, _) =>
        {
            if (_picardAuto.Checked && LocatePicard() is null) _picardAuto.Checked = false;
            SaveOptions();
        };
        _download.Click += async (_, _) => await AddLinksAsync();
        _cancel.Click += (_, _) => CancelAll();
        _retry.Click += async (_, _) => await RetryAsync(Items().Where(i => i.State == ItemState.Failed).ToList());
        _clear.Click += (_, _) => ClearFinished();
        _picard.Click += async (_, _) => await SendToPicardAsync(Items(), true);
        _list.DoubleClick += (_, _) =>
        {
            if (Selected().FirstOrDefault() is not { } item) return;
            if (item.File is { } file) OpenWithShell(file);
            else if (item.ErrorDetail is { } error) MessageBox.Show(this, error, item.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        _list.ClientSizeChanged += (_, _) => FitColumns();
        Shown += (_, _) => FitColumns();
    }

    private void SaveOptions()
    {
        _settings.Bitrate = _quality.SelectedIndex switch { 0 => 128, 2 => 320, _ => 192 };
        _settings.CoverArt = _cover.Checked;
        _settings.SendToPicard = _picardAuto.Checked;
        _settings.PicardScan = _picardScan.Checked;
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
                    if (AddItem(link.Id, link.Url, link.Url)) added++;
                    else duplicates++;
                    continue;
                }
                _status.Text = "Reading playlist…";
                try
                {
                    foreach (var entry in await _downloader.ListPlaylistAsync(link.Url, _adding.Token))
                        if (AddItem(entry.Id, new YouTubeLink(LinkKind.Video, entry.Id).Url, entry.Title)) added++;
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
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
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

    private bool AddItem(string id, string url, string title)
    {
        if (Items().Any(i => i.Id == id)) return false;
        _list.Items.Add(new DownloadItem(id, url, title));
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
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException
                                      or UnauthorizedAccessException or OperationCanceledException)
        {
            ShowProblem("Setup could not finish. Check your internet connection and try again.", e);
            return false;
        }
    }

    // ---- Queue ----

    private List<DownloadItem> Items() => [.. _list.Items.Cast<DownloadItem>()];
    private List<DownloadItem> Selected() => [.. _list.SelectedItems.Cast<DownloadItem>()];

    /// <summary>Starts waiting items while there is room, then refreshes the summary.</summary>
    private void Pump()
    {
        foreach (var item in Items().Where(i => i.State == ItemState.Waiting))
        {
            if (_running >= MaxParallel) break;
            _ = RunItemAsync(item);
        }
        UpdateSummary();
    }

    private async Task RunItemAsync(DownloadItem item)
    {
        _running++;
        item.Cancel = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        item.Set(ItemState.Working, "Starting…");
        var folder = _settings.OutputFolder;
        try
        {
            if (_history.TryGetValue(item.Id, out var saved) && File.Exists(saved)
                && string.Equals(Path.GetDirectoryName(saved), Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase))
            {
                item.SetTitle(Path.GetFileNameWithoutExtension(saved));
                item.Set(ItemState.Done, "Already downloaded", 100, saved);
                return;
            }

            var progress = new Progress<DownloadUpdate>(update =>
            {
                if (item.State != ItemState.Working) return; // a late report after the item ended
                if (update.Title is { } title) item.SetTitle(title);
                if (update.Percent is { } percent)
                {
                    item.Set(ItemState.Working, update.Converting ? "Converting to MP3…" : $"Downloading {percent:0}%", percent);
                    UpdateProgressBar();
                }
            });
            var file = await _downloader.DownloadAsync(item.Url, folder, _settings.Bitrate, _settings.CoverArt, progress, item.Cancel.Token);
            _history[item.Id] = file;
            TrySave(() => _files.SaveHistory(_history));
            item.Set(ItemState.Done, "Done", 100, file);
        }
        catch (OperationCanceledException) { item.Set(ItemState.Cancelled, "Cancelled"); }
        catch (DownloadException e) { item.Set(ItemState.Failed, e.Message, error: e.Detail); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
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
        if (_running == 0 && _settings.SendToPicard) await SendToPicardAsync(Items().Where(i => !i.SentToPicard).ToList(), false);
    }

    private async Task RetryAsync(IReadOnlyList<DownloadItem> items)
    {
        foreach (var item in items.Where(i => i.State is ItemState.Failed or ItemState.Cancelled))
            item.Set(ItemState.Waiting, "Waiting");
        await Task.Yield();
        Pump();
    }

    private void CancelAll()
    {
        _adding?.Cancel();
        CancelItems(Items());
    }

    private void CancelItems(IReadOnlyList<DownloadItem> items)
    {
        // Waiting items first, otherwise a cancelled download would let the next one start.
        foreach (var item in items.Where(i => i.State == ItemState.Waiting)) item.Set(ItemState.Cancelled, "Cancelled");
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
        var active = items.Any(i => !i.Finished);

        if (items.Count > 0)
            _status.Text = (active ? $"{done} of {items.Count} done" : $"Finished: {done} of {items.Count} saved")
                           + (failed > 0 ? $", {failed} failed" : "") + _note;
        else if (_adding is null) _status.Text = "Ready" + _note;
        _cancel.Enabled = active || _adding is not null;
        _retry.Enabled = failed > 0;
        _clear.Enabled = done > 0 || Count(ItemState.Cancelled) > 0;
        UpdateProgressBar();
    }

    private void UpdateProgressBar()
    {
        var items = Items();
        _progress.Value = items.Count == 0 ? 0
            : (int)Math.Clamp(items.Average(i => i.Finished ? 100 : i.Percent), 0, 100);
    }

    // ---- MusicBrainz Picard ----

    private async Task SendToPicardAsync(IReadOnlyList<DownloadItem> items, bool asked)
    {
        var ready = items.Where(i => i.State == ItemState.Done && File.Exists(i.File)).ToList();
        if (ready.Count == 0)
        {
            if (asked) _status.Text = "There are no finished MP3s to open in Picard yet.";
            return;
        }
        var picard = asked ? LocatePicard() : PicardLauncher.Find(_settings.PicardPath);
        if (picard is null)
        {
            if (!asked) _status.Text += "  Picard was not found, so the MP3s were not opened in it.";
            return;
        }
        // Marked before the wait, so a second batch finishing meanwhile does not send them again.
        foreach (var item in ready) item.SentToPicard = true;
        try
        {
            await PicardLauncher.OpenAsync(picard, [.. ready.Select(i => i.File!)], _settings.PicardScan);
            if (!IsDisposed) _status.Text = $"Opened {ready.Count} MP3{(ready.Count == 1 ? "" : "s")} in Picard.";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            foreach (var item in ready) item.SentToPicard = false;
            ShowProblem("Picard could not be opened.", e);
        }
    }

    private string? LocatePicard()
    {
        if (PicardLauncher.Find(_settings.PicardPath) is { } found) return found;

        var download = new TaskDialogButton("Get Picard (free)");
        var locate = new TaskDialogButton("Find it on this PC…");
        var page = new TaskDialogPage
        {
            Caption = "MusicBrainz Picard",
            Heading = "Picard isn't installed",
            Text = "MusicBrainz Picard identifies songs and fills in the artist, album and cover art. Install it, then try again.",
            Buttons = { download, locate, TaskDialogButton.Cancel },
        };
        var choice = TaskDialog.ShowDialog(this, page);
        if (choice == download) OpenWithShell(Picard.DownloadPage);
        if (choice != locate) return null;

        using var dialog = new OpenFileDialog { Title = "Find picard.exe", Filter = "Programs (*.exe)|*.exe" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return null;
        _settings.PicardPath = dialog.FileName;
        SaveOptions();
        return dialog.FileName;
    }

    // ---- Folders, dialogs and closing ----

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { InitialDirectory = _settings.OutputFolder, UseDescriptionForTitle = true, Description = "Save MP3s to" };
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
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { ShowProblem("That could not be opened.", e); }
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
            && MessageBox.Show(this, "Downloads are still running. Stop them and close?", Text,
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
