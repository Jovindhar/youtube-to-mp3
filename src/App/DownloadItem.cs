namespace YouTubeToMp3;

internal enum ItemState { Waiting, Working, Done, Failed, Cancelled }

/// <summary>One row of the download list.</summary>
internal sealed class DownloadItem(string id, string url, string title) : ListViewItem([title, "Waiting"])
{
    public string Id { get; } = id;
    public string Url { get; } = url;
    public ItemState State { get; private set; } = ItemState.Waiting;
    public double Percent { get; private set; }
    public string? File { get; private set; }
    public string? ErrorDetail { get; private set; }
    public CancellationTokenSource? Cancel { get; set; }
    public bool SentToPicard { get; set; }

    public bool Finished => State is ItemState.Done or ItemState.Failed or ItemState.Cancelled;

    public void SetTitle(string title) => SetText(0, title);

    public void Set(ItemState state, string status, double percent = 0, string? file = null, string? error = null)
    {
        State = state;
        Percent = percent;
        File = file;
        ErrorDetail = error;
        ToolTipText = error ?? file ?? "";
        ForeColor = state switch
        {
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
