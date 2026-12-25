using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Arc.Loader;

namespace Arc.Host;

internal sealed class TargetBuild
{
    public string GameId { get; private init; }
    public string GameVersion { get; private init; }
    public string LoaderVersion { get; private init; }

    public static TargetBuild Read(byte[] game)
    {
        using MemoryStream stream = new MemoryStream(game, false);
        using PEReader image = new PEReader(stream);
        if (!image.HasMetadata)
            throw new BadImageFormatException("Expected a managed game assembly.");
        MetadataReader reader = image.GetMetadataReader();
        string revision = null;
        string gameVersion = null;
        string loaderVersion = null;
        int modified = 0;
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            if (reader.StringComparer.Equals(type.Name, "BuildInfo") &&
                reader.StringComparer.Equals(type.Namespace, "ConsolesForever.Core"))
            {
                gameVersion = ConstantValue(reader, type, "LCE_BUILD_VERSION") as string;
                revision = ConstantValue(reader, type, "LCE_BUILD_COMMIT") as string;
                modified = ConstantValue(reader, type, "LCE_BUILD_DIRTY") as int? ?? 0;
            }
            if (reader.StringComparer.Equals(type.Name, nameof(ArcVersion)) &&
                reader.StringComparer.Equals(type.Namespace, typeof(ArcVersion).Namespace))
                loaderVersion = ConstantValue(reader, type, nameof(ArcVersion.Value)) as string;
        }

        return new TargetBuild
        {
            GameId = GameBuild.Id(revision, modified), GameVersion = gameVersion, LoaderVersion = loaderVersion
        };
    }

    private static object ConstantValue(MetadataReader reader, TypeDefinition type, string name)
    {
        foreach (FieldDefinitionHandle handle in type.GetFields())
        {
            FieldDefinition field = reader.GetFieldDefinition(handle);
            if (!reader.StringComparer.Equals(field.Name, name) || field.GetDefaultValue().IsNil)
                continue;
            Constant value = reader.GetConstant(field.GetDefaultValue());
            BlobReader bytes = reader.GetBlobReader(value.Value);
            return value.TypeCode switch
            {
                ConstantTypeCode.String => bytes.ReadUTF16(bytes.Length),
                ConstantTypeCode.Int32 => bytes.ReadInt32(),
                _ => null
            };
        }
        return null;
    }
}
