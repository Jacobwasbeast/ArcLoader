using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Arc.Loader;

namespace Arc.Host;

internal sealed class ModAssembly
{
    private readonly byte[] _image;
    private Arc.Metadata.Module _module;

    public Arc.Metadata.Module Metadata => _module ??= new Arc.Metadata.Module(
        Arc.Metadata.Image.Read(FilePath, _image ?? File.ReadAllBytes(FilePath)));

    public string Owner { get; }
    public string FilePath { get; }
    public AssemblyName Identity { get; }
    public List<AssemblyName> References { get; } = new();

    private ModAssembly(string owner, string path, Stream stream, byte[] bytes)
    {
        _image = bytes;
        Owner = owner;
        FilePath = path;
        using PEReader image = new PEReader(stream);
        if (!image.HasMetadata)
            throw new BadImageFormatException("Expected a managed DLL.");
        MetadataReader metadata = image.GetMetadataReader();
        if (!metadata.IsAssembly)
            throw new BadImageFormatException("Expected a managed assembly.");
        Identity = metadata.GetAssemblyDefinition().GetAssemblyName();
        foreach (AssemblyReferenceHandle handle in metadata.AssemblyReferences)
            References.Add(metadata.GetAssemblyReference(handle).GetAssemblyName());
    }

    public static ModAssembly Read(string owner, string path, byte[] bytes = null)
    {
        try
        {
            using Stream stream = bytes == null ? File.OpenRead(path) : new MemoryStream(bytes, false);
            return new ModAssembly(owner, path, stream, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException
                                   or ArgumentException)
        {
            throw new LoadException(owner + " cannot read " + path + ". " + ex.Message);
        }
    }

    public override string ToString()
    {
        return Owner + " (" + Identity.Name + " " + Identity.Version + " at " + FilePath + ")";
    }
}
