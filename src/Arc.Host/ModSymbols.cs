using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Arc.Loader;

namespace Arc.Host;

internal static class ModSymbols
{
    public static void WriteLocations(ModEntry mod, string output)
    {
        string assembly = Path.Combine(mod.Folder, mod.Manifest.Assembly);
        string symbols = Path.ChangeExtension(assembly, ".pdb");
        try
        {
            using MemoryStream bytes = new MemoryStream(mod.Assembly, false);
            using PEReader image = new PEReader(bytes);
            if (!image.TryOpenAssociatedPortablePdb(assembly, _ =>
                    File.Exists(symbols) ? File.OpenRead(symbols) : null, out var provider, out _))
                return;
            using (provider)
            using (StreamWriter lines = new StreamWriter(output))
                WritePoints(provider.GetMetadataReader(), lines);
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            Console.WriteLine(mod.Manifest.Id + ": source locations unavailable. " + error.Message);
        }
    }

    private static void WritePoints(MetadataReader reader, TextWriter lines)
    {
        foreach (MethodDebugInformationHandle handle in reader.MethodDebugInformation)
        {
            int row = MetadataTokens.GetRowNumber(handle);
            foreach (SequencePoint point in reader.GetMethodDebugInformation(handle).GetSequencePoints())
            {
                if (point.IsHidden || point.Document.IsNil)
                    continue;
                string path = reader.GetString(reader.GetDocument(point.Document).Name);
                if (path.Contains('\r') || path.Contains('\n'))
                    continue;
                lines.WriteLine(FormattableString.Invariant($"{row} {point.Offset} {path}({point.StartLine},{point.StartColumn})"));
            }
        }
    }
}
