using System;
using System.Buffers.Binary;
using System.IO;

namespace Arc.Host;

internal static class Switch2Program
{
    private const int HeaderSize = 0x80;
    private const int ModuleOffsetAt = 0x04;
    private const int ModuleHeaderSize = 0x1C;
    private const int ProgramSizeAt = 0x18;
    private const int CodeSizeAt = 0x24;

    public static byte[] ReadData(string path)
    {
        using FileStream file = File.OpenRead(path);
        byte[] header = new byte[HeaderSize];
        file.ReadExactly(header);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(ProgramSizeAt));
        int codeSize = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(CodeSizeAt));
        byte[] program = new byte[size];
        header.CopyTo(program, 0);
        int module = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(ModuleOffsetAt));
        file.Position = module;
        file.ReadExactly(program, module, ModuleHeaderSize);
        file.Position = codeSize;
        file.ReadExactly(program, codeSize, size - codeSize);
        return program;
    }
}
