namespace YouTubeToMp3.Core;

/// <summary>Finds, names and moves song files.</summary>
public static class SongFiles
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".m4a", ".flac", ".ogg", ".opus", ".wma", ".wav", ".aiff", ".aif", ".aac" };

    private const int MaxNameLength = 150;

    /// <summary>File-dialog pattern for the songs the app accepts.</summary>
    public static string DialogPattern => string.Join(";", Extensions.Select(e => "*" + e));

    /// <summary>Lists the songs among the given files, and inside the given folders.</summary>
    public static List<string> Find(IEnumerable<string> paths)
    {
        var everywhere = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        return paths
            .SelectMany(path => Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", everywhere) : [path])
            .Where(file => Extensions.Contains(Path.GetExtension(file)) && File.Exists(file))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static bool IsInside(string file, string folder) =>
        Path.GetFullPath(file).StartsWith(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    /// <summary>Makes "Artist - Title" safe to use as a Windows file name.</summary>
    public static string NameFor(string artist, string title)
    {
        var name = (artist == "" ? title : $"{artist} - {title}")
            .Replace(": ", " - ").Replace(':', '-').Replace('/', '-').Replace('\\', '-').Replace('|', '-').Replace('"', '\'');
        name = string.Concat(name.Where(c => !char.IsControl(c) && !"<>?*".Contains(c))).Trim();
        return name.Length <= MaxNameLength ? name : name[..MaxNameLength].TrimEnd();
    }

    /// <summary>Moves a file, adding (2), (3) and so on when the name is taken. Returns the new path.</summary>
    public static string MoveToFreeName(string file, string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var extension = Path.GetExtension(file);
        for (var n = 1; ; n++)
        {
            var target = Path.Combine(folder, n == 1 ? name + extension : $"{name} ({n}){extension}");
            if (File.Exists(target)) continue;
            try
            {
                File.Move(file, target);
                return target;
            }
            catch (IOException) when (File.Exists(target)) { } // another song took this name first
        }
    }

    /// <summary>Deletes a working folder, waiting for programs that are still letting go of it.</summary>
    public static async Task DeleteFolderAsync(string folder)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try { Directory.Delete(folder, true); return; }
            catch (DirectoryNotFoundException) { return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(300); }
        }
    }
}
