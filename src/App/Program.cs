using System.Runtime.InteropServices;

namespace YouTubeToMp3;

internal static class Program
{
    /// <param name="args">Songs or folders that were dropped onto the app's icon.</param>
    [STAThread]
    private static void Main(string[] args)
    {
        using var single = new Mutex(true, "YouTubeToMP3.SingleInstance", out var first);
        ApplicationConfiguration.Initialize();
        // Wine 9.0, which CrossOver 24 is built on, doesn't know the scaling mode that Initialize asks for, and
        // the app would crash when a menu opens. There its windows use the mode that every version knows.
        if (GetAwarenessFromDpiAwarenessContext(PerMonitorV2) < 0) SetThreadDpiAwarenessContext(SystemAware);
        if (!first)
        {
            MessageBox.Show("YouTube to MP3 is already open.", "YouTube to MP3");
            return;
        }
        Application.Run(new MainForm(args));
    }

    private const nint SystemAware = -2;
    private const nint PerMonitorV2 = -4;

    [DllImport("user32.dll")]
    private static extern int GetAwarenessFromDpiAwarenessContext(nint context);

    [DllImport("user32.dll")]
    private static extern nint SetThreadDpiAwarenessContext(nint context);
}
