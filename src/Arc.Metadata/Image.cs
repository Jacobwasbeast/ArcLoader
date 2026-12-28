using System.Collections.Generic;
using System.Text;

namespace Arc.Metadata;

public sealed class Image
{
    private static readonly string[] s_heapNames = { "#~", "#Strings", "#US", "#GUID", "#Blob" };

    public string Name { get; private set; }
    public string AssemblyName => RowCount(TableId.Assembly) > 0 ? String(Row(TableId.Assembly, 1)[7]) : Name;
    public byte[] File { get; private set; }
    public List<Section> Sections { get; private set; } = new List<Section>();
    public uint CliRva { get; private set; }
    public uint EntryPointToken { get; private set; }
    public string MetadataVersion { get; private set; }
    public uint SortedMask { get; private set; }
    public List<uint[]>[] Rows { get; private set; } = new List<uint[]>[Schema.TableCount];

    private byte[] _strings;
    private byte[] _blobs;
    private byte[] _userStrings;
    private byte[] _guids;
    private readonly ByteBuffer _extraStrings = new ByteBuffer();
    private readonly ByteBuffer _extraBlobs = new ByteBuffer();
    private readonly ByteBuffer _extraUserStrings = new ByteBuffer();
    private readonly Dictionary<string, uint> _stringIndex = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> _blobIndex = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> _userStringIndex = new Dictionary<string, uint>();
    private readonly Dictionary<uint, byte[]> _newBodies = new Dictionary<uint, byte[]>();
    private bool _stringIndexBuilt;

    public static Image Read(string name, byte[] file)
    {
        Image image = new Image();
        image.Name = name;
        image.File = file;
        image.Load();
        return image;
    }

    public int RowCount(TableId t)
    {
        return Rows[(int)t].Count;
    }

    public uint[] Row(TableId t, uint row)
    {
        List<uint[]> rows = Rows[(int)t];
        if (row == 0 || row > rows.Count)
            throw new MetadataException(Name + ": row " + row + " out of range in " + t);
        return rows[(int)row - 1];
    }

    public uint[] Row(uint token)
    {
        return Row(Token.Table(token), Token.Row(token));
    }

    public uint AddRow(TableId t, uint[] values)
    {
        if (values.Length != Schema.Columns[(int)t].Length)
            throw new MetadataException("wrong column count for " + t);
        if (Schema.IsSorted(t))
            throw new MetadataException("rows of sorted table " + t + " cannot be appended");
        Rows[(int)t].Add(values);
        return Token.Make(t, (uint)Rows[(int)t].Count);
    }

    public int RvaToOffset(uint rva)
    {
        for (int i = 0; i < Sections.Count; ++i)
        {
            Section s = Sections[i];
            uint span = s.VirtualSize > s.RawSize ? s.VirtualSize : s.RawSize;
            if (rva >= s.VirtualAddress && rva < s.VirtualAddress + span)
                return (int)(s.RawPointer + (rva - s.VirtualAddress));
        }

        throw new MetadataException(Name + ": rva " + rva.ToString("x") + " is not in a section");
    }

    public string String(uint offset)
    {
        byte[] heap;
        int at;
        if (offset < _strings.Length)
        {
            heap = _strings;
            at = (int)offset;
        }
        else
        {
            heap = _extraStrings.ToArray();
            at = (int)(offset - _strings.Length);
            if (at >= heap.Length)
                throw new MetadataException(Name + ": string offset out of range");
        }

        int end = at;
        while (heap[end] != 0)
            ++end;
        return Bytes.Utf8(heap, at, end - at);
    }

    public BlobReader Blob(uint offset)
    {
        byte[] heap;
        int at;
        if (offset < _blobs.Length)
        {
            heap = _blobs;
            at = (int)offset;
        }
        else
        {
            heap = _extraBlobs.ToArray();
            at = (int)(offset - _blobs.Length);
        }

        BlobReader r = new BlobReader(heap, at, heap.Length);
        int n = (int)r.Compressed();
        return new BlobReader(heap, r.At, r.At + n);
    }

    public byte[] BlobBytes(uint offset)
    {
        BlobReader r = Blob(offset);
        byte[] result = new byte[r.End - r.At];
        System.Array.Copy(r.Data, r.At, result, 0, result.Length);
        return result;
    }

    public string UserString(uint offset)
    {
        byte[] heap;
        int at;
        if (offset < _userStrings.Length)
        {
            heap = _userStrings;
            at = (int)offset;
        }
        else
        {
            heap = _extraUserStrings.ToArray();
            at = (int)(offset - _userStrings.Length);
        }

        BlobReader r = new BlobReader(heap, at, heap.Length);
        int n = (int)r.Compressed();
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i + 1 < n; i += 2)
            sb.Append((char)(heap[r.At + i] | (heap[r.At + i + 1] << 8)));
        return sb.ToString();
    }

    private void BuildStringIndex()
    {
        if (_stringIndexBuilt)
            return;
        _stringIndexBuilt = true;
        int at = 0;
        while (at < _strings.Length)
        {
            int end = at;
            while (end < _strings.Length && _strings[end] != 0)
                ++end;
            string s = Bytes.Utf8(_strings, at, end - at);
            if (!_stringIndex.ContainsKey(s))
                _stringIndex[s] = (uint)at;
            at = end + 1;
        }
    }

    public uint AddString(string s)
    {
        if (s == null || s.Length == 0)
            return 0;
        BuildStringIndex();
        if (_stringIndex.TryGetValue(s, out uint found))
            return found;
        uint offset = (uint)(_strings.Length + _extraStrings.Length);
        _extraStrings.Write(Encoding.UTF8.GetBytes(s));
        _extraStrings.U8(0);
        _stringIndex[s] = offset;
        return offset;
    }

    public uint AddBlob(byte[] data)
    {
        if (data.Length == 0)
            return 0;
        string key = System.Convert.ToBase64String(data);
        if (_blobIndex.TryGetValue(key, out uint found))
            return found;
        uint offset = (uint)(_blobs.Length + _extraBlobs.Length);
        _extraBlobs.Compressed((uint)data.Length);
        _extraBlobs.Write(data);
        _blobIndex[key] = offset;
        return offset;
    }

    public uint AddUserString(string s)
    {
        if (_userStringIndex.TryGetValue(s, out uint found))
            return Token.Make(TableId.UserString, found);
        uint offset = (uint)(_userStrings.Length + _extraUserStrings.Length);
        bool high = false;
        for (int i = 0; i < s.Length; ++i)
        {
            char c = s[i];
            if (c >= 0x7F || (c <= 0x08) || (c >= 0x0E && c <= 0x1F) || c == 0x27 || c == 0x2D)
                high = true;
        }

        _extraUserStrings.Compressed((uint)(s.Length * 2 + 1));
        for (int i = 0; i < s.Length; ++i)
            _extraUserStrings.U16(s[i]);
        _extraUserStrings.U8(high ? 1u : 0u);
        _userStringIndex[s] = offset;
        if (offset >= 0x1000000)
            throw new MetadataException("user string heap too large");
        return Token.Make(TableId.UserString, offset);
    }

    public void SetBody(uint methodRow, byte[] body)
    {
        _newBodies[methodRow] = body;
    }

    public bool HasNewBody(uint methodRow)
    {
        return _newBodies.ContainsKey(methodRow);
    }

    public byte[] NewBody(uint methodRow)
    {
        return _newBodies.TryGetValue(methodRow, out byte[] body) ? body : null;
    }

    private void Load()
    {
        byte[] f = File;
        if (f.Length < 0x80 || f[0] != 'M' || f[1] != 'Z')
            throw new MetadataException(Name + " is not a PE file");
        int pe = (int)Bytes.U32(f, 0x3C);
        if (Bytes.U32(f, pe) != 0x00004550)
            throw new MetadataException(Name + " has no PE signature");
        int sectionCount = Bytes.U16(f, pe + 6);
        int optSize = Bytes.U16(f, pe + 20);
        int opt = pe + 24;
        int dirs = opt + (Bytes.U16(f, opt) == 0x20B ? 112 : 96);
        CliRva = Bytes.U32(f, dirs + 14 * 8);
        int sec = opt + optSize;
        for (int i = 0; i < sectionCount; ++i)
        {
            int s = sec + i * 40;
            Section section = new Section();
            int n = 0;
            while (n < 8 && f[s + n] != 0)
                ++n;
            section.Name = Encoding.ASCII.GetString(f, s, n);
            section.VirtualSize = Bytes.U32(f, s + 8);
            section.VirtualAddress = Bytes.U32(f, s + 12);
            section.RawSize = Bytes.U32(f, s + 16);
            section.RawPointer = Bytes.U32(f, s + 20);
            section.Characteristics = Bytes.U32(f, s + 36);
            Sections.Add(section);
        }

        if (CliRva == 0)
            throw new MetadataException(Name + " has no CLI header");
        int cli = RvaToOffset(CliRva);
        EntryPointToken = Bytes.U32(f, cli + 20);
        int md = RvaToOffset(Bytes.U32(f, cli + 8));
        if (Bytes.U32(f, md) != 0x424A5342)
            throw new MetadataException(Name + " has a bad metadata signature");
        int versionLength = (int)Bytes.U32(f, md + 12);
        int vn = 0;
        while (vn < versionLength && f[md + 16 + vn] != 0)
            ++vn;
        MetadataVersion = Encoding.ASCII.GetString(f, md + 16, vn);
        int p = md + 16 + versionLength;
        int streams = Bytes.U16(f, p + 2);
        p += 4;
        int tables = -1;
        for (int i = 0; i < streams; ++i)
        {
            int off = (int)Bytes.U32(f, p);
            int size = (int)Bytes.U32(f, p + 4);
            int nameAt = p + 8;
            int nameEnd = nameAt;
            while (f[nameEnd] != 0)
                ++nameEnd;
            string name = Encoding.ASCII.GetString(f, nameAt, nameEnd - nameAt);
            byte[] data = new byte[size];
            System.Array.Copy(f, md + off, data, 0, size);
            if (name == "#~" || name == "#-")
            {
                if (name == "#-")
                    throw new MetadataException(Name + " uses uncompressed metadata tables");
                tables = md + off;
            }
            else if (name == "#Strings")
                _strings = data;
            else if (name == "#Blob")
                _blobs = data;
            else if (name == "#US")
                _userStrings = data;
            else if (name == "#GUID")
                _guids = data;

            p = nameEnd + 1;
            p = (p + 3) & ~3;
        }

        if (tables < 0 || _strings == null)
            throw new MetadataException(Name + " lacks metadata streams");
        if (_blobs == null)
            _blobs = new byte[] { 0 };
        if (_userStrings == null)
            _userStrings = new byte[] { 0 };
        if (_guids == null)
            _guids = new byte[0];
        ReadTables(f, tables);
    }

    private static int HeapWidth(int heapSizes, int bit)
    {
        return (heapSizes & bit) != 0 ? 4 : 2;
    }

    private static int[] ColumnSizes(TableId t, uint[] counts, int stringWidth, int guidWidth, int blobWidth)
    {
        byte[] cols = Schema.Columns[(int)t];
        int[] sizes = new int[cols.Length];
        for (int c = 0; c < cols.Length; ++c)
        {
            byte code = cols[c];
            if (code == Schema.U2)
                sizes[c] = 2;
            else if (code == Schema.U4)
                sizes[c] = 4;
            else if (code == Schema.Str)
                sizes[c] = stringWidth;
            else if (code == Schema.Guid)
                sizes[c] = guidWidth;
            else if (code == Schema.Blob)
                sizes[c] = blobWidth;
            else if ((code & Schema.Index) != 0)
                sizes[c] = counts[code & 0x3F] >= 0x10000 ? 4 : 2;
            else
            {
                Coded kind = (Coded)(code & 0x7F);
                uint limit = 1u << (16 - Schema.CodedBits[(int)kind]);
                int size = 2;
                byte[] tables = Schema.CodedTables[(int)kind];
                for (int i = 0; i < tables.Length; ++i)
                    if (!Schema.IsUnused(tables[i]) && counts[tables[i]] >= limit)
                        size = 4;
                sizes[c] = size;
            }
        }

        return sizes;
    }

    private void ReadTables(byte[] f, int at)
    {
        int heapSizes = f[at + 6];
        ulong valid = Bytes.U64(f, at + 8);
        SortedMask = (uint)Bytes.U64(f, at + 16);
        uint[] counts = new uint[64];
        int p = at + 24;
        for (int t = 0; t < 64; ++t)
        {
            if ((valid & (1ul << t)) == 0)
                continue;
            if (t >= Schema.TableCount)
                throw new MetadataException(Name + " has unsupported metadata table " + t);
            counts[t] = Bytes.U32(f, p);
            p += 4;
        }

        if ((heapSizes & 0x40) != 0)
            p += 4;
        int sw = HeapWidth(heapSizes, 1), gw = HeapWidth(heapSizes, 2), bw = HeapWidth(heapSizes, 4);
        for (int t = 0; t < Schema.TableCount; ++t)
        {
            TableId id = (TableId)t;
            byte[] cols = Schema.Columns[t];
            int[] sizes = ColumnSizes(id, counts, sw, gw, bw);
            List<uint[]> rows = new List<uint[]>((int)counts[t]);
            for (uint r = 0; r < counts[t]; ++r)
            {
                uint[] values = new uint[cols.Length];
                for (int c = 0; c < cols.Length; ++c)
                {
                    uint raw = sizes[c] == 2 ? Bytes.U16(f, p) : Bytes.U32(f, p);
                    p += sizes[c];
                    byte code = cols[c];
                    if ((code & Schema.Index) != 0)
                        values[c] = Token.Make((TableId)(code & 0x3F), raw);
                    else if ((code & Schema.CodedFlag) != 0)
                        values[c] = Schema.Decode((Coded)(code & 0x7F), raw);
                    else
                        values[c] = raw;
                }

                rows.Add(values);
            }

            Rows[t] = rows;
        }
    }

    private uint[] CountRows()
    {
        uint[] counts = new uint[64];
        for (int t = 0; t < Schema.TableCount; ++t)
            counts[t] = (uint)Rows[t].Count;
        return counts;
    }

    private int HeapSizes()
    {
        int heapSizes = 0;
        if (_strings.Length + _extraStrings.Length >= 0x10000)
            heapSizes |= 1;
        if (_guids.Length >= 0x10000)
            heapSizes |= 2;
        if (_blobs.Length + _extraBlobs.Length >= 0x10000)
            heapSizes |= 4;
        return heapSizes;
    }

    private static int TablesLength(uint[] counts, int heapSizes)
    {
        int sw = HeapWidth(heapSizes, 1), gw = HeapWidth(heapSizes, 2), bw = HeapWidth(heapSizes, 4);
        int length = 24;
        for (int t = 0; t < Schema.TableCount; ++t)
        {
            if (counts[t] == 0)
                continue;
            int row = 0;
            int[] sizes = ColumnSizes((TableId)t, counts, sw, gw, bw);
            for (int c = 0; c < sizes.Length; ++c)
                row += sizes[c];
            length += 4 + row * (int)counts[t];
        }

        return Align4(length);
    }

    private void WriteTables(ByteBuffer b, uint[] counts, int heapSizes)
    {
        int sw = HeapWidth(heapSizes, 1), gw = HeapWidth(heapSizes, 2), bw = HeapWidth(heapSizes, 4);
        ulong valid = 0;
        for (int t = 0; t < Schema.TableCount; ++t)
            if (counts[t] != 0)
                valid |= 1ul << t;
        b.U32(0);
        b.U8(2);
        b.U8(0);
        b.U8((uint)heapSizes);
        b.U8(1);
        b.U64(valid);
        ulong sorted = 0;
        for (int t = 0; t < Schema.TableCount; ++t)
            if (Schema.IsSorted((TableId)t))
                sorted |= 1ul << t;
        b.U64(sorted);
        for (int t = 0; t < Schema.TableCount; ++t)
            if (counts[t] != 0)
                b.U32(counts[t]);
        for (int t = 0; t < Schema.TableCount; ++t)
        {
            byte[] cols = Schema.Columns[t];
            int[] sizes = ColumnSizes((TableId)t, counts, sw, gw, bw);
            List<uint[]> rows = Rows[t];
            for (int r = 0; r < rows.Count; ++r)
            {
                uint[] values = rows[r];
                for (int c = 0; c < cols.Length; ++c)
                {
                    byte code = cols[c];
                    uint raw;
                    if ((code & Schema.Index) != 0)
                        raw = Token.Row(values[c]);
                    else if ((code & Schema.CodedFlag) != 0)
                        raw = Schema.Encode((Coded)(code & 0x7F), values[c]);
                    else
                        raw = values[c];
                    if (sizes[c] == 2)
                    {
                        if (raw > 0xFFFF)
                            throw new MetadataException("value too wide for a two-byte column in " + (TableId)t);
                        b.U16(raw);
                    }
                    else
                        b.U32(raw);
                }
            }
        }

        b.AlignTo(4);
    }

    private static int Align4(int length)
    {
        return (length + 3) & ~3;
    }

    private static void WriteHeap(ByteBuffer b, byte[] heap, ByteBuffer extra)
    {
        b.Write(heap);
        b.Write(extra);
        b.AlignTo(4);
    }

    private int[] HeapLengths(uint[] counts, int heapSizes)
    {
        return new[]
        {
            TablesLength(counts, heapSizes), Align4(_strings.Length + _extraStrings.Length),
            Align4(_userStrings.Length + _extraUserStrings.Length), _guids.Length,
            Align4(_blobs.Length + _extraBlobs.Length)
        };
    }

    private int MetadataHeaderLength()
    {
        int length = 20 + Align4(Encoding.ASCII.GetByteCount(MetadataVersion) + 1);
        for (int i = 0; i < s_heapNames.Length; ++i)
            length += 8 + Align4(s_heapNames[i].Length + 1);
        return length;
    }

    private void WriteMetadata(ByteBuffer b, uint[] counts, int heapSizes, int[] lengths)
    {
        byte[] version = Encoding.ASCII.GetBytes(MetadataVersion);
        int versionLength = Align4(version.Length + 1);
        b.U32(0x424A5342);
        b.U16(1);
        b.U16(1);
        b.U32(0);
        b.U32((uint)versionLength);
        b.Write(version);
        b.Zeros(versionLength - version.Length);
        b.U16(0);
        b.U16((uint)s_heapNames.Length);
        int offset = MetadataHeaderLength();
        for (int i = 0; i < s_heapNames.Length; ++i)
        {
            b.U32((uint)offset);
            b.U32((uint)lengths[i]);
            byte[] name = Encoding.ASCII.GetBytes(s_heapNames[i]);
            b.Write(name);
            b.Zeros(Align4(name.Length + 1) - name.Length);
            offset += lengths[i];
        }

        WriteTables(b, counts, heapSizes);
        WriteHeap(b, _strings, _extraStrings);
        WriteHeap(b, _userStrings, _extraUserStrings);
        b.Write(_guids);
        WriteHeap(b, _blobs, _extraBlobs);
    }

    private byte[] WithHeaderRoom(byte[] f, int needEnd)
    {
        int pe = (int)Bytes.U32(f, 0x3C);
        int sectionCount = Bytes.U16(f, pe + 6);
        int optSize = Bytes.U16(f, pe + 20);
        int opt = pe + 24;
        uint fileAlign = Bytes.U32(f, opt + 36);
        uint headersSize = Bytes.U32(f, opt + 60);
        uint firstVa = uint.MaxValue;
        for (int i = 0; i < Sections.Count; ++i)
            if (Sections[i].VirtualAddress < firstVa)
                firstVa = Sections[i].VirtualAddress;
        uint grown = Bytes.Align((uint)needEnd, fileAlign);
        if (grown > firstVa)
            throw new MetadataException(Name + ": no room in the PE header for another section");
        uint shift = grown - headersSize;
        byte[] output = new byte[f.Length + shift];
        System.Array.Copy(f, 0, output, 0, (int)headersSize);
        System.Array.Copy(f, (int)headersSize, output, (int)grown, f.Length - (int)headersSize);
        Bytes.Put32(output, opt + 60, grown);
        int secTable = opt + optSize;
        for (int i = 0; i < sectionCount; ++i)
        {
            int s = secTable + i * 40;
            uint raw = Bytes.U32(output, s + 20);
            if (raw != 0)
                Bytes.Put32(output, s + 20, raw + shift);
        }

        for (int i = 0; i < Sections.Count; ++i)
            if (Sections[i].RawPointer != 0)
                Sections[i].RawPointer += shift;
        int dirs = opt + (Bytes.U16(output, opt) == 0x20B ? 112 : 96);
        uint debugRva = Bytes.U32(output, dirs + 6 * 8);
        uint debugSize = Bytes.U32(output, dirs + 6 * 8 + 4);
        if (debugRva != 0)
        {
            int d = RvaToOffset(debugRva);
            for (uint e = 0; e + 28 <= debugSize; e += 28)
            {
                uint raw = Bytes.U32(output, d + (int)e + 24);
                if (raw != 0)
                    Bytes.Put32(output, d + (int)e + 24, raw + shift);
            }
        }

        uint certificates = Bytes.U32(output, dirs + 4 * 8);
        if (certificates != 0)
        {
            Bytes.Put32(output, dirs + 4 * 8, 0);
            Bytes.Put32(output, dirs + 4 * 8 + 4, 0);
        }

        return output;
    }

    public byte[] Write()
    {
        byte[] f = File;
        int pe = (int)Bytes.U32(f, 0x3C);
        int sectionCount = Bytes.U16(f, pe + 6);
        int optSize = Bytes.U16(f, pe + 20);
        int opt = pe + 24;
        uint sectionAlign = Bytes.U32(f, opt + 32);
        uint fileAlign = Bytes.U32(f, opt + 36);
        uint headersSize = Bytes.U32(f, opt + 60);
        int secTable = opt + optSize;
        int newHeader = secTable + sectionCount * 40;
        uint firstRaw = uint.MaxValue;
        for (int i = 0; i < Sections.Count; ++i)
            if (Sections[i].RawSize != 0 && Sections[i].RawPointer < firstRaw)
                firstRaw = Sections[i].RawPointer;
        if (newHeader + 40 > headersSize || newHeader + 40 > firstRaw)
        {
            List<Section> saved = new List<Section>();
            for (int i = 0; i < Sections.Count; ++i)
                saved.Add(new Section
                {
                    Name = Sections[i].Name,
                    VirtualAddress = Sections[i].VirtualAddress,
                    VirtualSize = Sections[i].VirtualSize,
                    RawPointer = Sections[i].RawPointer,
                    RawSize = Sections[i].RawSize,
                    Characteristics = Sections[i].Characteristics
                });
            byte[] original = File;
            File = WithHeaderRoom(f, newHeader + 40);
            try
            {
                return Write();
            }
            finally
            {
                File = original;
                Sections = saved;
            }
        }

        uint lastEnd = 0;
        for (int i = 0; i < Sections.Count; ++i)
        {
            uint end = Sections[i].VirtualAddress + Bytes.Align(Sections[i].VirtualSize, sectionAlign);
            if (end > lastEnd)
                lastEnd = end;
        }

        uint sectionRva = Bytes.Align(lastEnd, sectionAlign);

        List<uint> rows = new List<uint>(_newBodies.Keys);
        rows.Sort();
        int bodiesLength = 0;
        for (int i = 0; i < rows.Count; ++i)
        {
            bodiesLength = Align4(bodiesLength);
            Row(TableId.MethodDef, rows[i])[0] = sectionRva + (uint)bodiesLength;
            bodiesLength += _newBodies[rows[i]].Length;
        }

        bodiesLength = Align4(bodiesLength);
        uint[] counts = CountRows();
        int heapSizes = HeapSizes();
        int[] heapLengths = HeapLengths(counts, heapSizes);
        int metadataLength = MetadataHeaderLength();
        for (int i = 0; i < heapLengths.Length; ++i)
            metadataLength += heapLengths[i];
        uint metadataRva = sectionRva + (uint)bodiesLength;
        int sectionLength = bodiesLength + metadataLength;

        uint rawPointer = Bytes.Align((uint)f.Length, fileAlign);
        uint rawSize = Bytes.Align((uint)sectionLength, fileAlign);
        ByteBuffer content = new ByteBuffer((int)(rawPointer + rawSize));
        content.Write(f);
        content.Zeros((int)rawPointer - f.Length);
        for (int i = 0; i < rows.Count; ++i)
        {
            content.AlignTo(4);
            content.Write(_newBodies[rows[i]]);
        }

        content.AlignTo(4);
        WriteMetadata(content, counts, heapSizes, heapLengths);
        content.Zeros((int)rawSize - sectionLength);
        byte[] output = content.Take();

        output[newHeader] = (byte)'.';
        output[newHeader + 1] = (byte)'a';
        output[newHeader + 2] = (byte)'r';
        output[newHeader + 3] = (byte)'c';
        for (int i = 4; i < 8; ++i)
            output[newHeader + i] = 0;
        Bytes.Put32(output, newHeader + 8, (uint)sectionLength);
        Bytes.Put32(output, newHeader + 12, sectionRva);
        Bytes.Put32(output, newHeader + 16, rawSize);
        Bytes.Put32(output, newHeader + 20, rawPointer);
        for (int i = 24; i < 36; ++i)
            output[newHeader + i] = 0;
        Bytes.Put32(output, newHeader + 36, 0x40000040);
        Bytes.Put16(output, pe + 6, (uint)(sectionCount + 1));
        Bytes.Put32(output, opt + 56, Bytes.Align(sectionRva + (uint)sectionLength, sectionAlign));
        Bytes.Put32(output, opt + 64, 0);

        int cli = RvaToOffset(CliRva);
        Bytes.Put32(output, cli + 8, metadataRva);
        Bytes.Put32(output, cli + 12, (uint)metadataLength);
        uint flags = Bytes.U32(output, cli + 16);
        flags &= ~0x8u;
        flags &= ~0x4u;
        Bytes.Put32(output, cli + 16, flags);
        Bytes.Put32(output, cli + 20, EntryPointToken);
        for (int i = 64; i < 72; ++i)
            output[cli + i] = 0;
        return output;
    }
}
