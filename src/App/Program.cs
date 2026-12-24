namespace YouTubeToMp3;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, "YouTubeToMP3.SingleInstance", out var first);
        ApplicationConfiguration.Initialize();
        if (!first)
        {
            MessageBox.Show("YouTube to MP3 is already open.", "YouTube to MP3");
            return;
        }
        Application.Run(new MainForm());
    }
}
