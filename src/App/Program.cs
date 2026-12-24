namespace YouTubeToMp3;

internal static class Program
{
    /// <param name="args">Songs or folders that were dropped onto the app's icon.</param>
    [STAThread]
    private static void Main(string[] args)
    {
        using var single = new Mutex(true, "YouTubeToMP3.SingleInstance", out var first);
        ApplicationConfiguration.Initialize();
        if (!first)
        {
            MessageBox.Show("YouTube to MP3 is already open.", "YouTube to MP3");
            return;
        }
        Application.Run(new MainForm(args));
    }
}
