using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using YouTubeToMp3.Core;

namespace YouTubeToMp3;

/// <summary>Opens songs in a MusicBrainz Picard window, for checking or correcting them by hand.</summary>
internal static class PicardWindow
{
    /// <summary>Finds a Picard that was installed on this PC, which has the person's own settings.</summary>
    public static string? FindInstalled()
    {
        IEnumerable<string?> candidates =
        [
            InstallFolder(RegistryView.Registry64),
            InstallFolder(RegistryView.Registry32),
            Under(Environment.SpecialFolder.ProgramFiles, "MusicBrainz Picard"),
            Under(Environment.SpecialFolder.ProgramFilesX86, "MusicBrainz Picard"),
            // The Microsoft Store version is started through this alias.
            Under(Environment.SpecialFolder.LocalApplicationData, @"Microsoft\WindowsApps"),
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>Returns once the window is there, so that a second call finds it.</summary>
    /// <param name="settings">Where the app's own Picard keeps its settings. Null for one that was installed.</param>
    public static async Task OpenAsync(string picard, string? settings, IReadOnlyList<string> files, CancellationToken ct)
    {
        // Windows only lets a program come to the front with permission from the one in use.
        AllowSetForegroundWindow(AnyProcess);

        var understandsCommands = UnderstandsCommands(picard);
        if (understandsCommands && await SendToOpenWindowAsync(picard, files, ct)) return;

        var (arguments, count) = Picard.FirstLaunch(files, understandsCommands);
        var start = new ProcessStartInfo(picard) { UseShellExecute = false };
        if (settings is not null)
        {
            if (!File.Exists(settings)) await File.WriteAllTextAsync(settings, Picard.NoIntroduction, ct);
            // Without its folder, because the name of the pipe depends on what is written here.
            start.WorkingDirectory = Path.GetDirectoryName(settings);
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(Path.GetFileName(settings));
        }
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using (Process.Start(start)) { }

        for (var wait = 0; wait < 60 && Running(picard) is { Length: > 0 } running
            && running.All(p => p.MainWindowHandle == IntPtr.Zero); wait++) await Task.Delay(TimeSpan.FromSeconds(1), ct);

        var rest = files.Skip(count).ToList();
        if (rest.Count > 0 && !await SendToOpenWindowAsync(picard, rest, ct))
            throw new IOException($"Picard did not take the last {rest.Count} songs.");
    }

    private static Process[] Running(string picard) => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(picard));

    /// <summary>
    /// Sends songs to a Picard window that is already open. Starting Picard again with several files
    /// is not enough: the open window only receives the first one and the others are lost.
    /// </summary>
    private static async Task<bool> SendToOpenWindowAsync(string picard, IReadOnlyList<string> files, CancellationToken ct)
    {
        foreach (var name in Pipes(picard))
        {
            try { if (await SendAsync(name, files, ct)) return true; }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { } // it has just closed
        }
        return false;
    }

    private static IEnumerable<string> Pipes(string picard)
    {
        try
        {
            return Directory.GetFiles(@"\\.\pipe\").Select(path => Path.GetFileName(path))
                .Where(name => name.StartsWith("Picard_v") && name.EndsWith("_pipe_file"));
        }
        // Wine can't list pipes, but there the app always uses its own Picard.
        catch (IOException) { return Running(picard).Length > 0 ? [ToolManager.PicardPipe] : []; }
    }

    private static async Task<bool> SendAsync(string name, IReadOnlyList<string> files, CancellationToken ct)
    {
        foreach (var message in Picard.Messages(files))
        {
            await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut);
            await pipe.ConnectAsync(5000, ct);
            var window = WindowOf(pipe.SafePipeHandle);
            if (window == IntPtr.Zero) return false; // the one that SongFixer runs out of sight
            // Picard can do this too, but only once it is done with the songs it already has.
            if (IsIconic(window)) ShowWindow(window, Restore);
            SetForegroundWindow(window);
            await pipe.WriteAsync(message, ct);
            await pipe.FlushAsync(ct);
        }
        return true;
    }

    private static IntPtr WindowOf(SafePipeHandle pipe)
    {
        if (!GetNamedPipeServerProcessId(pipe, out var id)) return IntPtr.Zero;
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.MainWindowHandle;
        }
        catch (ArgumentException) { return IntPtr.Zero; }
    }

    private const uint AnyProcess = uint.MaxValue;
    private const int Restore = 9;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    private static bool UnderstandsCommands(string picard)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(picard);
            return new Version(info.FileMajorPart, info.FileMinorPart) >= new Version(2, 9);
        }
        catch (Exception e) when (e is IOException or Win32Exception) { return false; }
    }

    private static string? InstallFolder(RegistryView view)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
        using var key = root.OpenSubKey(@"Software\MusicBrainz\MusicBrainz Picard");
        return key?.GetValue("InstallDir") is string folder ? Path.Combine(folder, "picard.exe") : null;
    }

    private static string Under(Environment.SpecialFolder root, string folder) =>
        Path.Combine(Environment.GetFolderPath(root), folder, "picard.exe");
}
