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
        Read(mod, reader =>
        {
            using StreamWriter lines = new StreamWriter(output);
            WritePoints(reader, lines);
        });
    }

    public static string Locate(ModEntry mod, uint method, int offset)
    {
        string location = null;
        Read(mod, reader =>
        {
            var handle = MetadataTokens.MethodDebugInformationHandle((int)method);
            foreach (SequencePoint point in reader.GetMethodDebugInformation(handle).GetSequencePoints())
                if (!point.IsHidden && !point.Document.IsNil && point.Offset <= offset)
                    location = Describe(reader, point);
        });
        return location;
    }

    private static void Read(ModEntry mod, Action<MetadataReader> use)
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
                use(provider.GetMetadataReader());
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            Console.WriteLine(mod.Manifest.Id + ": source locations unavailable. " + error.Message);
        }
    }

    private static string Describe(MetadataReader reader, SequencePoint point)
    {
        return FormattableString.Invariant(
            $"{reader.GetString(reader.GetDocument(point.Document).Name)}({point.StartLine},{point.StartColumn})");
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
                string location = Describe(reader, point);
                if (location.Contains('\r') || location.Contains('\n'))
                    continue;
                lines.WriteLine(FormattableString.Invariant($"{row} {point.Offset} {location}"));
            }
        }
    }
}
