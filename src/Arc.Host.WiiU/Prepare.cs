using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Arc.Loader;
using Arc.Metadata;
using Arc.Mixin;
using ConsolesForever.Core;

namespace Arc.Host.WiiU;

public static unsafe class Prepare
{
    private const int ArgModsDir = 0;
    private const int ArgGameIl = 1;
    private const int ArgOutRpl = 5;
    private const int ArgKey = 6;
    private const string GameAssembly = "T4WiiU";
    private static readonly string[] sGameAliases = { "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever", "ConsolesForever.Platform.WiiU", "Arc.Runtime", "Arc.Game" };

    [DllImport("cafe", EntryPoint = "arc_request")]
    private static extern int Request(int which, byte* buffer, int size);

    [DllImport("cafe", EntryPoint = "arc_report")]
    private static extern void Report(int level, byte* text, int length);

    [DllImport("cafe", EntryPoint = "arc_compile")]
    private static extern int Compile(byte* image, int imageLength, uint* changed, int changedCount, byte* mods, int* modOffsets, int modCount, byte* error, int errorSize);

    private sealed class Sink : ILogSink
    {
        public void Write(string line)
        {
            Say(0, line);
        }
    }

    private static void Say(int level, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* p = bytes)
            Report(level, p, bytes.Length);
    }

    private static string Arg(int which)
    {
        int length = Request(which, null, 0);
        if (length < 0)
            throw new LoadException("the launcher did not pass request " + which);
        byte[] buffer = new byte[length];
        fixed (byte* p = buffer)
            Request(which, p, length);
        return Encoding.UTF8.GetString(buffer);
    }

    [ConsolesForever.Core.RtExport("k_arc_prepare")]
    public static int Run(int unused)
    {
        ModLoader.SetLog(new Sink());
        try
        {
            return RunPrepare();
        }
        catch (Exception e)
        {
            Say(2, "prepare failed: " + e.GetType().Name + ": " + e.Message);
            return 9;
        }
    }

    private static int RunPrepare()
    {
        string modsDir = Arg(ArgModsDir);
        string gamePath = Arg(ArgGameIl);
        string outRpl = Arg(ArgOutRpl);
        Say(0, "preparing mods from " + modsDir + " into " + outRpl + " (key " + Arg(ArgKey) + ")");

        byte[] game = File.ReadAllBytes(gamePath);
        List<ModEntry> builtIn = new List<ModEntry>();
        Manifest loader = new Manifest { Id = "arcloader", Name = "ArcLoader", Version = ArcVersion.Value, Description = "The Arc mod loader", Icon = "assets/arcloader/icon.png" };
        builtIn.Add(new ModEntry { Manifest = loader, Folder = "builtin", BuiltIn = true });

        List<string> scanErrors = new List<string>();
        List<string> aliases = new List<string>(sGameAliases);
        List<ModEntry> bundled = Discovery.ScanBundled(new DiskFiles(), Path.GetDirectoryName(gamePath).Replace('\\', '/') + "/bundled", scanErrors);
        for (int i = 0; i < bundled.Count; ++i)
        {
            builtIn.Add(bundled[i]);
            if (bundled[i].Manifest.Assembly != null)
                aliases.Add(Path.GetFileNameWithoutExtension(bundled[i].Manifest.Assembly));
        }
        List<ModEntry> found = Discovery.Scan(new DiskFiles(), modsDir, scanErrors);
        LoadPlan plan = Planner.Plan(builtIn, found, "wiiu", scanErrors,
            gameBuild: GameBuild.Id(BuildInfo.LCE_BUILD_COMMIT, BuildInfo.LCE_BUILD_DIRTY));
        for (int i = 0; i < plan.Warnings.Count; ++i)
            Say(1, plan.Warnings[i]);
        if (!plan.Ok)
        {
            for (int i = 0; i < plan.Errors.Count; ++i)
                Say(2, plan.Errors[i]);
            return 3;
        }

        long started = DateTime.UtcNow.Ticks;
        List<ModEntry> wovenMods = new List<ModEntry>();
        string gameDir = Path.GetDirectoryName(modsDir.TrimEnd('/')).Replace('\\', '/');
        WeaveResult woven = Pipeline.WeaveBundled(GameAssembly, game, aliases.ToArray(), plan, wovenMods, gameDir, gameDir + "/config");
        if (!woven.Ok)
        {
            for (int i = 0; i < woven.Errors.Count; ++i)
                Say(2, woven.Errors[i]);
            return 5;
        }
        long wove = DateTime.UtcNow.Ticks;
        Say(0, "wove " + woven.Injections.Count + " injections into " + woven.ChangedMethods.Count + " methods in "
               + ((wove - started) / 10000) + " ms");

        uint[] changed = woven.ChangedMethods.ToArray();
        int total = 0;
        for (int i = 0; i < wovenMods.Count; ++i)
            total += wovenMods[i].Assembly.Length;
        byte[] mods = new byte[total == 0 ? 1 : total];
        int[] offsets = new int[wovenMods.Count + 1];
        int at = 0;
        for (int i = 0; i < wovenMods.Count; ++i)
        {
            offsets[i] = at;
            Array.Copy(wovenMods[i].Assembly, 0, mods, at, wovenMods[i].Assembly.Length);
            at += wovenMods[i].Assembly.Length;
        }
        offsets[wovenMods.Count] = at;
        byte[] error = new byte[1024];
        int code;
        fixed (byte* image = woven.Image)
        fixed (uint* c = changed)
        fixed (byte* m = mods)
        fixed (int* o = offsets)
        fixed (byte* err = error)
            code = Compile(image, woven.Image.Length, c, changed.Length, m, o, wovenMods.Count, err, error.Length);
        if (code != 0)
        {
            int length = 0;
            while (length < error.Length && error[length] != 0)
                ++length;
            Say(2, "compile failed: " + Encoding.UTF8.GetString(error, 0, length));
            return 6;
        }
        Say(0, "compiled in " + ((DateTime.UtcNow.Ticks - wove) / 10000) + " ms");
        return 0;
    }
}
