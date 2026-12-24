using System.Diagnostics;
using Microsoft.Win32;
using YouTubeToMp3.Core;

namespace YouTubeToMp3;

/// <summary>Finds MusicBrainz Picard on this PC and opens files in it.</summary>
internal static class PicardLauncher
{
    public static string? Find(string? chosen)
    {
        IEnumerable<string?> candidates =
        [
            chosen,
            InstallFolder(RegistryView.Registry64),
            InstallFolder(RegistryView.Registry32),
            Under(Environment.SpecialFolder.ProgramFiles, "MusicBrainz Picard"),
            Under(Environment.SpecialFolder.ProgramFilesX86, "MusicBrainz Picard"),
            Under(Environment.SpecialFolder.LocalApplicationData, @"Programs\MusicBrainz Picard"),
            // The Microsoft Store version is started through this alias.
            Under(Environment.SpecialFolder.LocalApplicationData, @"Microsoft\WindowsApps"),
        ];
        return candidates.FirstOrDefault(path => !string.IsNullOrEmpty(path) && File.Exists(path));
    }

    public static async Task OpenAsync(string picard, IReadOnlyList<string> files, bool scan)
    {
        var launches = Picard.BuildLaunches(files, scan, ReadVersion(picard));
        for (var i = 0; i < launches.Count; i++)
        {
            // Later batches go to the window the first one opened, so let it start.
            if (i > 0) await Task.Delay(TimeSpan.FromSeconds(10));
            var start = new ProcessStartInfo(picard) { UseShellExecute = false };
            foreach (var arg in launches[i]) start.ArgumentList.Add(arg);
            using var process = Process.Start(start);
        }
    }

    private static Version? ReadVersion(string picard)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(picard);
            return info.FileMajorPart > 0 ? new Version(info.FileMajorPart, info.FileMinorPart) : null;
        }
        catch (IOException) { return null; }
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
