#include "c1meta.h"

namespace c1
{

enum { cF2 = 1, cF4 = 2, cStr = 3, cGuid = 4, cBlob = 5, cIdx = 0x40, cCoded = 0x80 };
enum
{
    kTypeDefOrRef, kHasConstant, kHasCustomAttribute, kHasFieldMarshal, kHasDeclSecurity, kMemberRefParent, kHasSemantics,
    kMethodDefOrRef, kMemberForwarded, kImplementation, kCustomAttributeType, kResolutionScope, kTypeOrMethodDef, kCodedCount
};

static const uint8_t kSchema[kTableCount][10] = {
    {cF2, cStr, cGuid, cGuid, cGuid},
    {cCoded | kResolutionScope, cStr, cStr},
    {cF4, cStr, cStr, cCoded | kTypeDefOrRef, cIdx | tField, cIdx | tMethodDef},
    {cIdx | tField},
    {cF2, cStr, cBlob},
    {cIdx | tMethodDef},
    {cF4, cF2, cF2, cStr, cBlob, cIdx | tParam},
    {cIdx | tParam},
    {cF2, cF2, cStr},
    {cIdx | tTypeDef, cCoded | kTypeDefOrRef},
    {cCoded | kMemberRefParent, cStr, cBlob},
    {cF2, cCoded | kHasConstant, cBlob},
    {cCoded | kHasCustomAttribute, cCoded | kCustomAttributeType, cBlob},
    {cCoded | kHasFieldMarshal, cBlob},
    {cF2, cCoded | kHasDeclSecurity, cBlob},
    {cF2, cF4, cIdx | tTypeDef},
    {cF4, cIdx | tField},
    {cBlob},
    {cIdx | tTypeDef, cIdx | tEvent},
    {cIdx | tEvent},
    {cF2, cStr, cCoded | kTypeDefOrRef},
    {cIdx | tTypeDef, cIdx | tProperty},
    {cIdx | tProperty},
    {cF2, cStr, cBlob},
    {cF2, cIdx | tMethodDef, cCoded | kHasSemantics},
    {cIdx | tTypeDef, cCoded | kMethodDefOrRef, cCoded | kMethodDefOrRef},
    {cStr},
    {cBlob},
    {cF2, cCoded | kMemberForwarded, cStr, cIdx | tModuleRef},
    {cF4, cIdx | tField},
    {cF4, cF4},
    {cF4},
    {cF4, cF2, cF2, cF2, cF2, cF4, cBlob, cStr, cStr},
    {cF4},
    {cF4, cF4, cF4},
    {cF2, cF2, cF2, cF2, cF4, cBlob, cStr, cStr, cBlob},
    {cF4, cIdx | tAssemblyRef},
    {cF4, cF4, cF4, cIdx | tAssemblyRef},
    {cF4, cStr, cBlob},
    {cF4, cF4, cStr, cStr, cCoded | kImplementation},
    {cF4, cF4, cStr, cCoded | kImplementation},
    {cIdx | tTypeDef, cIdx | tTypeDef},
    {cF2, cF2, cCoded | kTypeOrMethodDef, cStr},
    {cCoded | kMethodDefOrRef, cBlob},
    {cIdx | tGenericParam, cCoded | kTypeDefOrRef},
};

static const int kNone = 0xFF;
static const uint8_t kCodedTables[kCodedCount][24] = {
    {tTypeDef, tTypeRef, tTypeSpec, kNone},
    {tField, tParam, tProperty, kNone},
    {tMethodDef, tField, tTypeRef, tTypeDef, tParam, tInterfaceImpl, tMemberRef, tModule, tDeclSecurity, tProperty, tEvent,
     tStandAloneSig, tModuleRef, tTypeSpec, tAssembly, tAssemblyRef, tFile, tExportedType, tManifestResource, tGenericParam,
     tGenericParamConstraint, tMethodSpec, kNone},
    {tField, tParam, kNone},
    {tTypeDef, tMethodDef, tAssembly, kNone},
    {tTypeDef, tTypeRef, tModuleRef, tMethodDef, tTypeSpec, kNone},
    {tEvent, tProperty, kNone},
    {tMethodDef, tMemberRef, kNone},
    {tField, tMethodDef, kNone},
    {tFile, tAssemblyRef, tExportedType, kNone},
    {kNone - 1, kNone - 1, tMethodDef, tMemberRef, kNone - 1, kNone},
    {tModule, tModuleRef, tAssemblyRef, tTypeRef, kNone},
    {tTypeDef, tMethodDef, kNone},
};
static const uint8_t kCodedBits[kCodedCount] = {2, 2, 5, 1, 2, 3, 1, 1, 1, 2, 3, 2, 1};

uint8_t SigReader::byte()
{
    if (at >= end)
        fail("signature overrun");
    return *at++;
}

uint32_t SigReader::compressed()
{
    uint8_t b = byte();
    if ((b & 0x80) == 0)
        return b;
    if ((b & 0xC0) == 0x80)
        return ((uint32_t)(b & 0x3F) << 8) | byte();
    uint32_t v = (uint32_t)(b & 0x1F) << 24;
    v |= (uint32_t)byte() << 16;
    v |= (uint32_t)byte() << 8;
    v |= byte();
    return v;
}

uint32_t SigReader::typeDefOrRef()
{
    uint32_t v = compressed();
    static const uint32_t kTables[3] = {tTypeDef, tTypeRef, tTypeSpec};
    if ((v & 3) == 3)
        fail("bad TypeDefOrRef in signature");
    return (kTables[v & 3] << 24) | (v >> 2);
}

const uint8_t* Assembly::rva(uint32_t r) const
{
    for (uint32_t i = 0; i < sectionCount; ++i)
    {
        const Section& s = sections[i];
        uint32_t span = s.vsize > s.rawSize ? s.vsize : s.rawSize;
        if (r >= s.va && r < s.va + span)
        {
            uint32_t off = s.raw + (r - s.va);
            if (off >= fileSize)
                fail("rva outside file in", name);
            return file + off;
        }
    }
    failf("unmapped rva", r);
}

const uint8_t* Assembly::row(int table, uint32_t index) const
{
    if (index == 0 || index > rows[table])
        failf("metadata row out of range in table", (uint32_t)table);
    return tables[table] + (index - 1) * rowSize[table];
}

uint32_t Assembly::col(int table, uint32_t index, int column) const
{
    const uint8_t* p = row(table, index) + colOffset[table][column];
    return colSize[table][column] == 2 ? le16(p) : le32(p);
}

const char* Assembly::str(uint32_t offset) const
{
    if (offset >= stringsSize)
        fail("string heap offset out of range in", name);
    return (const char*)strings + offset;
}

Blob Assembly::blob(uint32_t offset) const
{
    if (offset >= blobsSize)
        fail("blob offset out of range in", name);
    SigReader r{blobs + offset, blobs + blobsSize};
    uint32_t n = r.compressed();
    return Blob{r.at, n};
}

uint32_t Assembly::typeFieldStart(uint32_t typeRow) const
{
    return col(tTypeDef, typeRow, 4);
}

uint32_t Assembly::typeFieldEnd(uint32_t typeRow) const
{
    return typeRow < rows[tTypeDef] ? col(tTypeDef, typeRow + 1, 4) : rows[tField] + 1;
}

uint32_t Assembly::typeMethodStart(uint32_t typeRow) const
{
    return col(tTypeDef, typeRow, 5);
}

uint32_t Assembly::typeMethodEnd(uint32_t typeRow) const
{
    return typeRow < rows[tTypeDef] ? col(tTypeDef, typeRow + 1, 5) : rows[tMethodDef] + 1;
}

static uint32_t ownerByList(const Assembly& a, uint32_t item, int column)
{
    uint32_t lo = 1, hi = a.rows[tTypeDef];
    uint32_t found = 0;
    while (lo <= hi)
    {
        uint32_t mid = (lo + hi) / 2;
        if (a.col(tTypeDef, mid, column) <= item)
        {
            found = mid;
            lo = mid + 1;
        }
        else
            hi = mid - 1;
    }
    return found;
}

uint32_t Assembly::methodOwner(uint32_t methodRow) const
{
    return ownerByList(*this, methodRow, 5);
}

uint32_t Assembly::fieldOwner(uint32_t fieldRow) const
{
    return ownerByList(*this, fieldRow, 4);
}

static uint32_t sortedFind(const Assembly& a, int table, int keyColumn, uint32_t key)
{
    uint32_t lo = 1, hi = a.rows[table];
    while (lo <= hi)
    {
        uint32_t mid = (lo + hi) / 2;
        uint32_t v = a.col(table, mid, keyColumn);
        if (v == key)
            return mid;
        if (v < key)
            lo = mid + 1;
        else
            hi = mid - 1;
    }
    return 0;
}

uint32_t Assembly::enclosingType(uint32_t typeRow) const
{
    uint32_t r = sortedFind(*this, tNestedClass, 0, typeRow);
    return r ? col(tNestedClass, r, 1) : 0;
}

uint32_t Assembly::fieldRva(uint32_t fieldRow) const
{
    uint32_t r = sortedFind(*this, tFieldRVA, 1, fieldRow);
    return r ? col(tFieldRVA, r, 0) : 0;
}

uint32_t Assembly::classSize(uint32_t typeRow) const
{
    uint32_t r = sortedFind(*this, tClassLayout, 2, typeRow);
    return r ? col(tClassLayout, r, 1) : 0;
}

uint32_t Assembly::classPacking(uint32_t typeRow) const
{
    uint32_t r = sortedFind(*this, tClassLayout, 2, typeRow);
    return r ? col(tClassLayout, r, 0) : 0;
}

uint32_t Assembly::fieldOffset(uint32_t fieldRow) const
{
    uint32_t r = sortedFind(*this, tFieldLayout, 1, fieldRow);
    return r ? col(tFieldLayout, r, 0) : 0;
}

MethodBody Assembly::body(uint32_t methodRow) const
{
    MethodBody b{};
    uint32_t r = col(tMethodDef, methodRow, 0);
    if (!r)
        fail("method has no body in", name);
    const uint8_t* p = rva(r);
    if ((p[0] & 3) == 2)
    {
        b.il = p + 1;
        b.ilSize = p[0] >> 2;
        b.maxStack = 8;
        return b;
    }
    if ((p[0] & 3) != 3)
        fail("bad method header in", name);
    uint32_t flags = le16(p) & 0xFFF;
    uint32_t headerSize = (p[1] >> 4) * 4;
    b.maxStack = le16(p + 2);
    b.ilSize = le32(p + 4);
    b.localSig = le32(p + 8);
    b.initLocals = (flags & 0x10) != 0;
    b.hasEh = (flags & 0x8) != 0;
    b.il = p + headerSize;
    if (b.il + b.ilSize > file + fileSize)
        fail("method body overruns file in", name);
    if (!b.hasEh)
        return b;
    const uint8_t* q = b.il + b.ilSize;
    Vec<EhClause> clauses;
    for (;;)
    {
        q = (const uint8_t*)(((uintptr_t)q + 3) & ~(uintptr_t)3);
        uint8_t kind = q[0];
        bool fat = (kind & 0x40) != 0;
        uint32_t dataSize = fat ? (uint32_t)q[1] | ((uint32_t)q[2] << 8) | ((uint32_t)q[3] << 16) : q[1];
        if ((kind & 0x3F) == 1)
        {
            uint32_t count = fat ? (dataSize - 4) / 24 : (dataSize - 4) / 12;
            for (uint32_t k = 0; k < count; ++k)
            {
                EhClause c{};
                if (fat)
                {
                    const uint8_t* e = q + 4 + k * 24;
                    c.flags = le32(e);
                    c.tryStart = le32(e + 4);
                    c.tryEnd = c.tryStart + le32(e + 8);
                    c.handlerStart = le32(e + 12);
                    c.handlerEnd = c.handlerStart + le32(e + 16);
                    c.classToken = le32(e + 20);
                }
                else
                {
                    const uint8_t* e = q + 4 + k * 12;
                    c.flags = le16(e);
                    c.tryStart = le16(e + 2);
                    c.tryEnd = c.tryStart + e[4];
                    c.handlerStart = le16(e + 5);
                    c.handlerEnd = c.handlerStart + e[7];
                    c.classToken = le32(e + 8);
                }
                if (c.flags & 1)
                {
                    c.filterStart = c.classToken;
                    c.classToken = 0;
                }
                clauses.push(c);
            }
        }
        q += dataSize;
        if (!(kind & 0x80))
            break;
    }
    b.clauses = clauses.items;
    b.clauseCount = clauses.count;
    return b;
}

uint32_t Assembly::findNested(uint32_t outerRow, const char* nested) const
{
    for (uint32_t i = 1; i <= rows[tNestedClass]; ++i)
        if (col(tNestedClass, i, 1) == outerRow && sameText(str(col(tTypeDef, col(tNestedClass, i, 0), 1)), nested))
            return col(tNestedClass, i, 0);
    return 0;
}

const char* Assembly::assemblyName() const
{
    if (!rows[tAssembly])
        return name;
    return str(col(tAssembly, 1, 7));
}

uint32_t Assembly::findType(const char* ns, const char* tname) const
{
    Text key;
    key.add(ns);
    key.addChar('.');
    key.add(tname);
    return (uint32_t)(uintptr_t)typeIndex.get(key.data);
}

static uint32_t codedSize(const uint32_t* rows, int kind)
{
    uint32_t limit = 1u << (16 - kCodedBits[kind]);
    for (int i = 0; kCodedTables[kind][i] != kNone; ++i)
    {
        uint8_t t = kCodedTables[kind][i];
        if (t < kTableCount && rows[t] >= limit)
            return 4;
    }
    return 2;
}

void loadAssembly(Assembly& a, const char* name, const uint8_t* file, uint32_t size)
{
    a = Assembly();
    a.name = name;
    a.file = file;
    a.fileSize = size;
    if (size < 0x100 || file[0] != 'M' || file[1] != 'Z')
        fail("not a PE file:", name);
    uint32_t pe = le32(file + 0x3C);
    if (pe + 24 > size || le32(file + pe) != 0x00004550)
        fail("no PE signature in", name);
    uint32_t sectionCount = le16(file + pe + 6);
    uint32_t optSize = le16(file + pe + 20);
    const uint8_t* opt = file + pe + 24;
    uint32_t magic = le16(opt);
    uint32_t dirOffset = magic == 0x20B ? 112 : 96;
    uint32_t cliRva = le32(opt + dirOffset + 14 * 8);
    const uint8_t* sec = opt + optSize;
    if (sectionCount > 16)
        fail("too many PE sections in", name);
    a.sectionCount = sectionCount;
    for (uint32_t i = 0; i < sectionCount; ++i)
    {
        const uint8_t* s = sec + i * 40;
        a.sections[i] = Assembly::Section{le32(s + 12), le32(s + 8), le32(s + 20), le32(s + 16)};
    }
    if (!cliRva)
        fail("no CLI header in", name);
    const uint8_t* cli = a.rva(cliRva);
    const uint8_t* md = a.rva(le32(cli + 8));
    if (le32(md) != 0x424A5342)
        fail("bad metadata signature in", name);
    uint32_t versionLen = le32(md + 12);
    const uint8_t* p = md + 16 + versionLen;
    uint32_t streams = le16(p + 2);
    p += 4;
    const uint8_t* tableStream = 0;
    for (uint32_t i = 0; i < streams; ++i)
    {
        uint32_t off = le32(p);
        uint32_t ssize = le32(p + 4);
        const char* sname = (const char*)p + 8;
        uint32_t n = textLen(sname) + 1;
        if (sameText(sname, "#~") || sameText(sname, "#-"))
            tableStream = md + off;
        else if (sameText(sname, "#Strings"))
        {
            a.strings = md + off;
            a.stringsSize = ssize;
        }
        else if (sameText(sname, "#Blob"))
        {
            a.blobs = md + off;
            a.blobsSize = ssize;
        }
        else if (sameText(sname, "#US"))
        {
            a.userStrings = md + off;
            a.userStringsSize = ssize;
        }
        p += 8 + ((n + 3) & ~3u);
    }
    if (!tableStream || !a.strings || !a.blobs)
        fail("missing metadata streams in", name);
    uint8_t heaps = tableStream[6];
    a.wideStrings = (heaps & 1) != 0;
    a.wideGuids = (heaps & 2) != 0;
    a.wideBlobs = (heaps & 4) != 0;
    uint64_t valid = le64(tableStream + 8);
    const uint8_t* rowCounts = tableStream + 24;
    for (int t = 0; t < 64; ++t)
    {
        if (!(valid & (1ull << t)))
            continue;
        if (t >= kTableCount)
            fail("unsupported metadata table in", name);
        a.rows[t] = le32(rowCounts);
        rowCounts += 4;
    }
    if (heaps & 0x40)
        rowCounts += 4;
    const uint8_t* data = rowCounts;
    for (int t = 0; t < kTableCount; ++t)
    {
        uint32_t off = 0;
        for (int c = 0; c < 10 && kSchema[t][c]; ++c)
        {
            uint8_t code = kSchema[t][c];
            uint32_t s;
            if (code == cF2)
                s = 2;
            else if (code == cF4)
                s = 4;
            else if (code == cStr)
                s = a.wideStrings ? 4 : 2;
            else if (code == cGuid)
                s = a.wideGuids ? 4 : 2;
            else if (code == cBlob)
                s = a.wideBlobs ? 4 : 2;
            else if (code & cIdx)
                s = a.rows[code & 0x3F] >= 0x10000 ? 4 : 2;
            else
                s = codedSize(a.rows, code & 0x7F);
            a.colOffset[t][c] = (uint8_t)off;
            a.colSize[t][c] = (uint8_t)s;
            off += s;
        }
        a.rowSize[t] = off;
        a.tables[t] = data;
        data += off * a.rows[t];
    }
    if (data > file + size)
        fail("metadata tables overrun file in", name);
    for (uint32_t t = 1; t <= a.rows[tTypeDef]; ++t)
    {
        uint32_t flags = a.col(tTypeDef, t, 0);
        if ((flags & 7) >= 2)
            continue;
        Text key;
        key.add(a.str(a.col(tTypeDef, t, 2)));
        key.addChar('.');
        key.add(a.str(a.col(tTypeDef, t, 1)));
        a.typeIndex.put(key.intern(), (void*)(uintptr_t)t);
    }
}

}
