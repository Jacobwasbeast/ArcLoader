using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using Arc.Loader;

namespace Arc.Host;

internal sealed class PackagedFiles : IDisposable
{
    private const uint None = uint.MaxValue;
    private const int HeaderSize = 0x50;
    private const int DirectoryNameAt = 0x18;
    private const int FileNameAt = 0x20;

    private readonly FileStream _file;
    private readonly bool _bigEndian;
    private readonly long _start;
    private readonly byte[] _folders;
    private readonly byte[] _files;
    private readonly long _data;

    public PackagedFiles(string path)
    {
        _file = File.OpenRead(path);
        try
        {
            byte[] head = Read(0, HeaderSize);
            _bigEndian = head.AsSpan(0, 4).SequenceEqual("WUHB"u8);
            if (!_bigEndian)
                _start = FindSwitch2Files(head, path);
            byte[] header = Read(_start, HeaderSize);
            _folders = Read(_start + Long(header, 0x18), Long(header, 0x20));
            _files = Read(_start + Long(header, 0x38), Long(header, 0x40));
            _data = _start + Long(header, 0x48);
        }
        catch
        {
            _file.Dispose();
            throw;
        }
    }

    public byte[] ReadFile(string path)
    {
        int slash = path.LastIndexOf('/');
        uint folder = FindFolder(path[..Math.Max(slash, 0)]);
        for (uint at = Int(_folders, folder + 12); at != None; at = Int(_files, at + 4))
        {
            if (Name(_files, at, FileNameAt) == path[(slash + 1)..])
                return Read(_data + Long(_files, at + 8), Long(_files, at + 16));
        }

        throw new FileNotFoundException(_file.Name + " has no " + path + ". Use a game build that supports mods.");
    }

    public void Extract(string folder, string destination)
    {
        ExtractFolder(FindFolder(folder), destination);
    }

    public void Dispose()
    {
        _file.Dispose();
    }

    private void ExtractFolder(uint folder, string destination)
    {
        Directory.CreateDirectory(destination);
        for (uint at = Int(_folders, folder + 12); at != None; at = Int(_files, at + 4))
        {
            byte[] content = Read(_data + Long(_files, at + 8), Long(_files, at + 16));
            File.WriteAllBytes(Path.Combine(destination, SafeName(_files, at, FileNameAt)), content);
        }

        for (uint at = Int(_folders, folder + 8); at != None; at = Int(_folders, at + 4))
            ExtractFolder(at, Path.Combine(destination, SafeName(_folders, at, DirectoryNameAt)));
    }

    private uint FindFolder(string path)
    {
        uint folder = 0;
        foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            uint at = Int(_folders, folder + 8);
            while (at != None && Name(_folders, at, DirectoryNameAt) != part)
                at = Int(_folders, at + 4);
            if (at == None)
                throw new FileNotFoundException(_file.Name + " has no " + path + ". Use a game build that supports mods.");
            folder = at;
        }

        return folder;
    }

    private long FindSwitch2Files(byte[] head, string path)
    {
        if (!head.AsSpan(0x10, 4).SequenceEqual("NRO0"u8))
            throw new LoadException(path + " is not a Wii U or Switch 2 game file.");
        uint assets = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x18));
        byte[] section = Read(assets, 0x38);
        if (!section.AsSpan(0, 4).SequenceEqual("ASET"u8))
            throw new LoadException(path + " has no packaged files.");
        return assets + Long(section, 0x28);
    }

    private byte[] Read(long at, long size)
    {
        if (at < 0 || size < 0 || at + size > _file.Length)
            throw new LoadException(_file.Name + " is damaged or incomplete.");
        byte[] bytes = new byte[size];
        _file.Position = at;
        _file.ReadExactly(bytes);
        return bytes;
    }

    private string SafeName(byte[] table, uint at, int nameAt)
    {
        string name = Name(table, at, nameAt);
        if (name.Length == 0 || name is "." or ".." || name.AsSpan().IndexOfAny('/', '\\', ':') >= 0)
            throw new LoadException(_file.Name + " contains the file name '" + name + "'.");
        return name;
    }

    private string Name(byte[] table, uint at, int nameAt)
    {
        int length = (int)Int(table, at + (uint)nameAt - 4);
        return Encoding.UTF8.GetString(table, (int)at + nameAt, length);
    }

    private uint Int(byte[] bytes, uint at)
    {
        ReadOnlySpan<byte> value = bytes.AsSpan((int)at);
        return _bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(value) : BinaryPrimitives.ReadUInt32LittleEndian(value);
    }

    private long Long(byte[] bytes, uint at)
    {
        ReadOnlySpan<byte> value = bytes.AsSpan((int)at);
        return _bigEndian ? BinaryPrimitives.ReadInt64BigEndian(value) : BinaryPrimitives.ReadInt64LittleEndian(value);
    }
}
