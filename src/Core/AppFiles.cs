using System.Text.Json;

namespace YouTubeToMp3.Core;

public sealed class Settings
{
    public string OutputFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "YouTube to MP3");
    public int Bitrate { get; set; } = 192;
    public bool CoverArt { get; set; } = true;
    public bool FixNames { get; set; } = true;
}

/// <summary>Where the app keeps its settings, helper programs and temporary files.</summary>
public sealed class AppFiles
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Root { get; }
    public string Tools => Path.Combine(Root, "tools");
    public string Work => Path.Combine(Root, "work");
    private string SettingsFile => Path.Combine(Root, "settings.json");
    private string HistoryFile => Path.Combine(Root, "history.json");

    public AppFiles(string? root = null)
    {
        Root = root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YouTubeToMP3");
        Directory.CreateDirectory(Root);
    }

    public Settings LoadSettings() => Load<Settings>(SettingsFile);
    public void SaveSettings(Settings settings) => Save(SettingsFile, settings);

    /// <summary>
    /// Video id, or path of a song that was already on this PC, to the file it was saved as.
    /// Lets the app skip links and songs it has dealt with before.
    /// </summary>
    public Dictionary<string, string> LoadHistory() => Load<Dictionary<string, string>>(HistoryFile);
    public void SaveHistory(Dictionary<string, string> history) => Save(HistoryFile, history);

    /// <summary>Removes partial downloads left by a run that was closed or crashed.</summary>
    public void ClearWork()
    {
        try { if (Directory.Exists(Work)) Directory.Delete(Work, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static T Load<T>(string file) where T : new()
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file)) ?? new T() : new T(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new T(); }
    }

    private static void Save<T>(string file, T value)
    {
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Json));
        File.Move(temp, file, true);
    }
}
