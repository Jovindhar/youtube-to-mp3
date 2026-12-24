using System.ComponentModel;
using System.Diagnostics;

namespace YouTubeToMp3.Core;

internal static class ProcessStop
{
    /// <summary>
    /// Ends a program, and whatever it started, the moment the token is cancelled. Waiting for a later chance
    /// would leave it running when the app itself is being closed.
    /// </summary>
    public static CancellationTokenRegistration StopOn(this Process process, CancellationToken ct) => ct.Register(() =>
    {
        try { process.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException) { } // it had already ended
    });
}
