using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Arc.Host;

internal static class GameRestart
{
    public const string Option = "--signal-restart";

    private const int SettleMilliseconds = 700;

    private static int s_requested;

    public static string WatchedFile { get; set; }

    public static void Request(string reason)
    {
        if (Environment.GetEnvironmentVariable("DOTNET_WATCH") != "1" || WatchedFile == null)
        {
            Log.Warn("arcloader", reason + ". Restart the game to use it.");
            return;
        }

        if (Interlocked.Exchange(ref s_requested, 1) != 0)
            return;
        Log.Info("arcloader", reason + ". Restarting the game.");
        var signal = new ProcessStartInfo(Environment.ProcessPath)
        {
            ArgumentList =
            {
                Path.Combine(AppContext.BaseDirectory, "ArcLoader.dll"), Option,
                Environment.ProcessId.ToString(), WatchedFile
            }
        };
        foreach (string name in new[] { "DOTNET_STARTUP_HOOKS", "DOTNET_WATCH", "DOTNET_MODIFIABLE_ASSEMBLIES" })
            signal.Environment.Remove(name);
        Process.Start(signal);
        Environment.Exit(0);
    }

    public static int Signal(string process, string file)
    {
        try
        {
            using Process game = Process.GetProcessById(int.Parse(process));
            game.WaitForExit();
        }
        catch (ArgumentException)
        {
        }

        Thread.Sleep(SettleMilliseconds);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
        return 0;
    }
}
