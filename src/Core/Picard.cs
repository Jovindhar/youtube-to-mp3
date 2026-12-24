using System.Text;

namespace YouTubeToMp3.Core;

/// <summary>What it takes to start Picard and to send songs to it.</summary>
public static class Picard
{
    /// <summary>Settings that skip the windows Picard shows the first time: a welcome, or an offer of a newer version.</summary>
    public const string NoIntroduction = """
        [persist]
        setup_wizard_completed=true
        tutorial_disabled=true

        [setting]
        show_new_user_dialog=false
        check_for_updates=false

        """;

    // Windows refuses command lines over 32,767 characters, and Picard reads at most 65,536 bytes at a time.
    private const int MaxCommandLength = 30_000;
    private const int MaxMessageBytes = 60_000;

    /// <summary>
    /// Returns the arguments that start Picard with as many songs as fit, and how many that is.
    /// SCAN makes it identify songs by their sound, which Picard understands since version 2.9.
    /// </summary>
    public static (IReadOnlyList<string> Arguments, int Count) FirstLaunch(IReadOnlyList<string> files, bool understandsCommands)
    {
        var length = 0;
        var fitting = files.TakeWhile(file => (length += file.Length + 3) <= MaxCommandLength).ToList();
        return (understandsCommands ? ["-e", "LOAD", .. fitting, "-e", "SCAN"] : fitting, fitting.Count);
    }

    /// <summary>Returns the messages that make a Picard window that is already open load the songs.</summary>
    public static IEnumerable<byte[]> Messages(IEnumerable<string> files)
    {
        var message = new List<byte>();
        foreach (var command in files.Select(file => "LOAD " + file).Append("SCAN"))
        {
            var bytes = Encoding.UTF8.GetBytes(command + "\0");
            if (message.Count + bytes.Length > MaxMessageBytes)
            {
                yield return [.. message];
                message.Clear();
            }
            message.AddRange(bytes);
        }
        yield return [.. message];
    }
}
