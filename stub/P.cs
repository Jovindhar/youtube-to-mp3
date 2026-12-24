using System.Diagnostics;
var me = Environment.ProcessPath!;
if (me.EndsWith("picard.exe")) { File.AppendAllLines(@"C:\picard.log", args.Append("--")); return 0; }
var url = args[^1];
if (args.Contains("--flat-playlist")) { Console.WriteLine("ccccccccccc\tPlaylist one"); Console.WriteLine("slowslowslo\tSlow two"); return 0; }
var p = new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(me)!, "yt-dlp-real.exe")) { UseShellExecute = false };
foreach (var a in args[..^1]) p.ArgumentList.Add(a);
p.ArgumentList.Add("http://127.0.0.1:8123/" + url.Split('=')[^1] + ".html");
using var x = Process.Start(p)!; x.WaitForExit(); return x.ExitCode;
