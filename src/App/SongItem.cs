namespace YouTubeToMp3;

internal enum ItemState { Waiting, Downloading, WaitingForFix, Fixing, Done, Failed, Cancelled }

/// <summary>One row of the list: a video to download, or a song that was already on this PC.</summary>
internal sealed class SongItem : ListViewItem
{
    /// <summary>The video id, or the original path of a song that was already on this PC.</summary>
    public string Id { get; }
    public string? Url { get; }
    public ItemState State { get; private set; }
    public double Percent { get; private set; }

    /// <summary>Where the song is now, once there is one.</summary>
    public string? File { get; private set; }
    public string? ErrorDetail { get; private set; }

    /// <summary>True when its name and album art were looked for but not found.</summary>
    public bool NotRecognised { get; private set; }
    public CancellationTokenSource? Cancel { get; set; }

    public bool IsDownload => Url is not null;
    public bool Finished => State is ItemState.Done or ItemState.Failed or ItemState.Cancelled;

    /// <summary>True for a download that was saved, but whose name and album art could not be looked for.</summary>
    public bool NotChecked => State == ItemState.Done && ErrorDetail is not null;

    private SongItem(string id, string? url, string title) : base([title, "Waiting"])
    {
        Id = id;
        Url = url;
    }

    public static SongItem ForVideo(string id, string url, string title) => new(id, url, title);

    public static SongItem ForFile(string file) =>
        new(file, null, Path.GetFileNameWithoutExtension(file)) { File = file, State = ItemState.WaitingForFix, ToolTipText = file };

    public void SetTitle(string title) => SetText(0, title);

    public void Set(ItemState state, string status, double percent = 0, string? file = null, string? error = null, bool notRecognised = false)
    {
        State = state;
        Percent = percent;
        ErrorDetail = error;
        NotRecognised = notRecognised;
        if (file is not null)
        {
            File = file;
            SetTitle(Path.GetFileNameWithoutExtension(file));
        }
        ToolTipText = error ?? File ?? "";
        ForeColor = state switch
        {
            ItemState.Done when notRecognised || error is not null => Color.FromArgb(0x9A, 0x5B, 0x00),
            ItemState.Done => Color.FromArgb(0x1B, 0x7F, 0x3B),
            ItemState.Failed => Color.FromArgb(0xB7, 0x1C, 0x1C),
            ItemState.Cancelled => SystemColors.GrayText,
            _ => SystemColors.WindowText,
        };
        SetText(1, status);
    }

    private void SetText(int column, string text)
    {
        if (SubItems[column].Text != text) SubItems[column].Text = text;
    }
}
