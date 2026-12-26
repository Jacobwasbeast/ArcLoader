using System;
using Arc.Loader;

namespace Arc.Host;

internal static class FileWrites
{
    private static readonly (string Type, string Method)[] s_writes =
    {
        ("ConsolesForever.Platform.FileApi", "WriteFile"),
        ("ConsolesForever.Levels.Storage.SaveFolderFs", "Write"),
        ("System.IO.File", "Write"),
        ("System.IO.File", "Append")
    };

    public static void Report(ModEntry mod, LaunchDiagnostics diagnostics)
    {
        var calls = new ModCalls(mod);
        calls.Visit(call =>
        {
            if (calls.TryGetExternal(call.Target, out string type, out string method) && IsWrite(type, method))
                diagnostics.Warning("ARC035", type + "." + method + " holds up the game until the file is written",
                    "Save with SavedFiles.Write from Arc API.", calls.Locate(call));
        });
    }

    private static bool IsWrite(string type, string method)
    {
        return !method.EndsWith("Async", StringComparison.Ordinal) && Array.Exists(s_writes,
            write => type == write.Type && method.StartsWith(write.Method, StringComparison.Ordinal));
    }
}
