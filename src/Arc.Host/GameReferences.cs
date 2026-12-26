using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Arc.Metadata;

namespace Arc.Host;

internal static class GameReferences
{
    public static bool Check(ModAssembly source, GameContext context, HashSet<string> targets, string absent,
        LaunchDiagnostics diagnostics)
    {
        if (!source.References.Exists(reference => targets.Contains(reference.Name)))
            return true;
        try
        {
            using var file = File.OpenRead(source.FilePath);
            using var image = new PEReader(file, PEStreamOptions.PrefetchMetadata);
            MetadataReader metadata = image.GetMetadataReader();
            var selected = new Dictionary<AssemblyReferenceHandle, string>();
            foreach (AssemblyReferenceHandle handle in metadata.AssemblyReferences)
            {
                string name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
                if (targets.Contains(name))
                    selected.Add(handle, name);
            }

            System.Reflection.Module module = null;
            foreach (MemberReferenceHandle handle in metadata.MemberReferences)
            {
                MemberReference member = metadata.GetMemberReference(handle);
                EntityHandle parent = DeclaringType(metadata, member.Parent);
                if (parent.Kind != HandleKind.TypeReference)
                    continue;
                TypeReference type = metadata.GetTypeReference((TypeReferenceHandle)parent);
                AssemblyReferenceHandle scope = DeclaringAssembly(metadata, type);
                if (!selected.TryGetValue(scope, out string assembly))
                    continue;

                module ??= context.LoadFromAssemblyName(source.Identity).ManifestModule;
                try
                {
                    module.ResolveMember(MetadataTokens.GetToken(handle));
                }
                catch (FileNotFoundException error) when (IsAssembly(error.FileName, absent))
                {
                    continue;
                }
                catch (Exception error) when (error is MissingMemberException or TypeLoadException or ArgumentException)
                {
                    diagnostics.Error("ARC022", source.Identity.Name + " needs " + metadata.GetString(type.Name) + "::" +
                                      metadata.GetString(member.Name) + " from " + assembly +
                                      ". " + error.GetBaseException().Message, "Use the matching game and mod builds or rebuild the mod against this installation.", source.Owner);
                    return false;
                }
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
        {
            diagnostics.Error("ARC017", source + ": " + error.Message, "Check the mod assembly and its dependencies.", source.Owner);
            return false;
        }
    }

    private static bool IsAssembly(string file, string name)
    {
        return file != null && string.Equals(new AssemblyName(file).Name, name, StringComparison.OrdinalIgnoreCase);
    }

    private static EntityHandle DeclaringType(MetadataReader metadata, EntityHandle parent)
    {
        if (parent.Kind != HandleKind.TypeSpecification)
            return parent;
        BlobHandle signature = metadata.GetTypeSpecification((TypeSpecificationHandle)parent).Signature;
        byte[] bytes = metadata.GetBlobBytes(signature);
        var reader = new Arc.Metadata.BlobReader(bytes, 0, bytes.Length);
        SigType type = SigType.Read(ref reader);
        return type.Kind == SigKind.GenericInst && !type.IsOpen
            ? MetadataTokens.EntityHandle((int)type.Inner.Token)
            : default;
    }

    private static AssemblyReferenceHandle DeclaringAssembly(MetadataReader metadata, TypeReference type)
    {
        EntityHandle scope = type.ResolutionScope;
        int remaining = metadata.TypeReferences.Count;
        while (scope.Kind == HandleKind.TypeReference)
        {
            if (--remaining == 0)
                throw new BadImageFormatException("Circular enclosing type reference.");
            scope = metadata.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        }
        return scope.Kind == HandleKind.AssemblyReference ? (AssemblyReferenceHandle)scope : default;
    }
}
