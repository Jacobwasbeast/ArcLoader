#include "c1image.h"
#include "c1target.h"

namespace c1
{

namespace
{

struct RplSection
{
    uint32_t name;
    uint32_t type;
    uint32_t flags;
    uint32_t addr;
    uint32_t offset;
    uint32_t size;
    uint32_t link;
    uint32_t info;
    uint32_t align;
    uint32_t entsize;
    uint32_t memSize;
    const uint8_t* raw;
    uint32_t rawSize;
    uint8_t* data;
    uint32_t dataSize;
    bool loaded;
    bool dirty;
};

struct RplReloc
{
    uint32_t offset;
    uint32_t info;
    int32_t addend;
};

struct Rpl
{
    const uint8_t* file;
    uint32_t fileSize;
    InflateFn inflate;
    Vec<RplSection> sections;
    uint32_t text;
    uint32_t symtab;
    uint32_t fileinfo;
    uint32_t crcs;
    uint32_t textSymbol;
    uint32_t dataSymbol;
    uint32_t dataSymbolAddr;
    uint32_t importSymbols;
    uint32_t codeEnd;
    uint32_t dataEnd;
    uint32_t textSize;
    uint32_t dataSize;
};

enum { kRelAddr32 = 1, kRelLo = 4, kRelHa = 6, kRelRel24 = 10 };

const uint32_t kShtNull = 0, kShtProgbits = 1, kShtSymtab = 2, kShtRela = 4, kShtNobits = 8;
const uint32_t kShtRplExports = 0x80000001u, kShtRplImports = 0x80000002u, kShtRplCrcs = 0x80000003u, kShtRplFileinfo = 0x80000004u;
const uint32_t kShfWrite = 1, kShfAlloc = 2, kShfExec = 4, kShfZlib = 0x08000000u;
const uint32_t kCodeBase = 0x02000000u, kDataBase = 0x10000000u, kLoadBase = 0xC0000000u;
const uint32_t kBranchRange = 0x02000000u;
const uint32_t kImportStub[] = {0x3D600000u, 0x396B0000u, 0x7D6903A6u, 0x4E800420u};

uint32_t crcTable[256];
bool crcReady;

uint32_t crc32Of(const uint8_t* p, uint32_t n)
{
    if (!crcReady)
    {
        for (uint32_t i = 0; i < 256; ++i)
        {
            uint32_t c = i;
            for (int k = 0; k < 8; ++k)
                c = (c & 1) ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            crcTable[i] = c;
        }
        crcReady = true;
    }
    uint32_t c = 0xFFFFFFFFu;
    for (uint32_t i = 0; i < n; ++i)
        c = crcTable[(c ^ p[i]) & 0xFF] ^ (c >> 8);
    return c ^ 0xFFFFFFFFu;
}

uint32_t alignUp(uint32_t v, uint32_t a)
{
    return a > 1 ? (v + a - 1) & ~(a - 1) : v;
}

uint8_t* rplSectionData(Rpl& r, uint32_t index);

bool isImport(Rpl& r, uint32_t symbol)
{
    const uint8_t* e = rplSectionData(r, r.symtab) + symbol * 16;
    uint32_t section = ((uint32_t)e[14] << 8) | e[15];
    return section < r.sections.count && r.sections[section].type == kShtRplImports;
}

void rplParse(Rpl& r, const uint8_t* file, uint32_t size, InflateFn inflate)
{
    r = Rpl();
    r.file = file;
    r.fileSize = size;
    r.inflate = inflate;
    if (size < 52 || file[0] != 0x7F || file[1] != 'E' || file[4] != 1 || file[5] != 2)
        fail("game.rpl is not a 32-bit big-endian ELF");
    uint32_t shoff = be32(file + 0x20);
    uint32_t shnum = ((uint32_t)file[0x30] << 8) | file[0x31];
    for (uint32_t i = 0; i < shnum; ++i)
    {
        const uint8_t* h = file + shoff + i * 40;
        RplSection s{};
        s.name = be32(h);
        s.type = be32(h + 4);
        s.flags = be32(h + 8);
        s.addr = be32(h + 12);
        s.offset = be32(h + 16);
        s.size = be32(h + 20);
        s.link = be32(h + 24);
        s.info = be32(h + 28);
        s.align = be32(h + 32);
        s.entsize = be32(h + 36);
        if (s.type != kShtNobits && s.offset && s.size)
        {
            if (s.offset + s.size > size)
                fail("game.rpl section overruns the file");
            s.raw = file + s.offset;
            s.rawSize = s.size;
        }
        s.memSize = (s.flags & kShfZlib) && s.raw && s.rawSize >= 4 ? be32(s.raw) : s.size;
        r.sections.push(s);
    }
    r.text = r.symtab = r.fileinfo = r.crcs = 0xFFFFFFFFu;
    uint32_t lowestData = 0xFFFFFFFFu;
    uint32_t lowestDataIndex = 0xFFFFFFFFu;
    for (uint32_t i = 0; i < r.sections.count; ++i)
    {
        RplSection& s = r.sections[i];
        if (s.type == kShtSymtab)
            r.symtab = i;
        else if (s.type == kShtRplFileinfo)
            r.fileinfo = i;
        else if (s.type == kShtRplCrcs)
            r.crcs = i;
        if ((s.flags & kShfAlloc) && s.addr >= kCodeBase && s.addr < kDataBase)
        {
            if ((s.flags & kShfExec) && (r.text == 0xFFFFFFFFu || s.memSize > r.sections[r.text].memSize))
                r.text = i;
            if (s.addr + s.memSize > r.codeEnd)
                r.codeEnd = s.addr + s.memSize;
        }
        if ((s.flags & kShfAlloc) && s.addr >= kDataBase && s.addr < kLoadBase)
        {
            if (s.addr + s.memSize > r.dataEnd)
                r.dataEnd = s.addr + s.memSize;
            if (s.addr < lowestData && s.type != kShtNobits)
            {
                lowestData = s.addr;
                lowestDataIndex = i;
            }
        }
    }
    if (r.text == 0xFFFFFFFFu || r.symtab == 0xFFFFFFFFu || r.fileinfo == 0xFFFFFFFFu || r.crcs == 0xFFFFFFFFu || lowestDataIndex == 0xFFFFFFFFu)
        fail("game.rpl lacks .text, a symbol table, RPL_CRCS or RPL_FILEINFO");
    if (r.fileinfo != r.sections.count - 1 || r.crcs != r.sections.count - 2)
        fail("game.rpl does not end with RPL_CRCS and RPL_FILEINFO");
    uint8_t* fi = rplSectionData(r, r.fileinfo);
    r.textSize = be32(fi + 4);
    r.dataSize = be32(fi + 12);
    uint8_t* sym = rplSectionData(r, r.symtab);
    uint32_t count = r.sections[r.symtab].dataSize / 16;
    r.textSymbol = r.dataSymbol = 0xFFFFFFFFu;
    for (uint32_t i = 0; i < count; ++i)
    {
        const uint8_t* e = sym + i * 16;
        r.importSymbols += isImport(r, i);
        uint32_t info = e[12];
        uint32_t shndx = ((uint32_t)e[14] << 8) | e[15];
        if ((info & 0xF) != 3)
            continue;
        if (shndx == r.text)
            r.textSymbol = i;
        if (shndx == lowestDataIndex)
        {
            r.dataSymbol = i;
            r.dataSymbolAddr = r.sections[lowestDataIndex].addr;
        }
    }
    if (r.textSymbol == 0xFFFFFFFFu || r.dataSymbol == 0xFFFFFFFFu)
        fail("game.rpl has no section symbols for .text or the first data section");
}

uint8_t* rplSectionData(Rpl& r, uint32_t index)
{
    RplSection& s = r.sections[index];
    if (s.loaded)
        return s.data;
    s.loaded = true;
    if (!s.raw)
    {
        s.data = 0;
        s.dataSize = 0;
        return 0;
    }
    if (s.flags & kShfZlib)
    {
        uint32_t size = be32(s.raw);
        s.data = allocArray<uint8_t>(size + 4);
        if (!r.inflate || !r.inflate(s.data, size, s.raw + 4, s.rawSize - 4))
            fail("could not inflate a game.rpl section");
        s.dataSize = size;
    }
    else
    {
        s.data = allocArray<uint8_t>(s.rawSize + 4);
        copyBytes(s.data, s.raw, s.rawSize);
        s.dataSize = s.rawSize;
    }
    return s.data;
}

int sectionAt(Rpl& r, uint32_t addr)
{
    for (uint32_t i = 0; i < r.sections.count; ++i)
    {
        RplSection& s = r.sections[i];
        if (!(s.flags & kShfAlloc) || s.addr >= kLoadBase)
            continue;
        if (addr >= s.addr && addr < s.addr + s.memSize)
            return (int)i;
    }
    return -1;
}

bool rplWordAt(Rpl& r, uint32_t addr, uint32_t* value)
{
    int i = sectionAt(r, addr);
    if (i < 0)
        return false;
    RplSection& s = r.sections[(uint32_t)i];
    if (s.type == kShtNobits)
    {
        *value = 0;
        return true;
    }
    uint8_t* d = rplSectionData(r, (uint32_t)i);
    uint32_t at = addr - s.addr;
    if (at + 4 > s.dataSize)
        return false;
    *value = be32(d + at);
    return true;
}

uint32_t rplStubBase(const Rpl& r)
{
    uint32_t end = kCodeBase + r.textSize;
    if (r.codeEnd > end)
        end = r.codeEnd;
    return alignUp(end, 64);
}

uint32_t rplArcTextBase(const Rpl& r)
{
    return rplStubBase(r) + alignUp(r.importSymbols * sizeof(kImportStub), 64);
}

uint32_t rplArcDataBase(const Rpl& r)
{
    uint32_t end = kDataBase + r.dataSize;
    if (r.dataEnd > end)
        end = r.dataEnd;
    return alignUp(end, 64);
}

int relaFor(Rpl& r, uint32_t target)
{
    for (uint32_t i = 0; i < r.sections.count; ++i)
        if (r.sections[i].type == kShtRela && r.sections[i].info == target)
            return (int)i;
    return -1;
}

RplReloc makeReloc(Rpl& r, uint32_t at, uint8_t type, uint32_t target)
{
    RplReloc x;
    x.offset = at;
    if (target >= kCodeBase && target < kDataBase)
    {
        x.info = (r.textSymbol << 8) | type;
        x.addend = (int32_t)(target - r.sections[r.text].addr);
    }
    else if (target >= kDataBase && target < kLoadBase)
    {
        x.info = (r.dataSymbol << 8) | type;
        x.addend = (int32_t)(target - r.dataSymbolAddr);
    }
    else
        fail("relocation target outside the code and data regions");
    return x;
}

struct RelaEdit
{
    int section;
    Vec<uint32_t> remove;
    Vec<RplReloc> add;
};

RelaEdit* editFor(Vec<RelaEdit*>& edits, int section)
{
    for (uint32_t i = 0; i < edits.count; ++i)
        if (edits[i]->section == section)
            return edits[i];
    RelaEdit* e = (RelaEdit*)alloc(sizeof(RelaEdit));
    e->section = section;
    e->remove = Vec<uint32_t>();
    e->add = Vec<RplReloc>();
    edits.push(e);
    return e;
}

void sortU32(uint32_t* v, uint32_t n)
{
    for (uint32_t gap = n / 2; gap; gap /= 2)
        for (uint32_t i = gap; i < n; ++i)
        {
            uint32_t x = v[i];
            uint32_t j = i;
            while (j >= gap && v[j - gap] > x)
            {
                v[j] = v[j - gap];
                j -= gap;
            }
            v[j] = x;
        }
}

bool hasU32(const uint32_t* v, uint32_t n, uint32_t x)
{
    uint32_t lo = 0, hi = n;
    while (lo < hi)
    {
        uint32_t mid = (lo + hi) / 2;
        if (v[mid] < x)
            lo = mid + 1;
        else if (v[mid] > x)
            hi = mid;
        else
            return true;
    }
    return false;
}

void applyRelaEdit(Rpl& r, RelaEdit* e)
{
    RplSection& s = r.sections[(uint32_t)e->section];
    uint8_t* d = rplSectionData(r, (uint32_t)e->section);
    uint32_t count = s.dataSize / 12;
    sortU32(e->remove.items, e->remove.count);
    uint32_t keep = 0;
    for (uint32_t i = 0; i < count; ++i)
    {
        uint32_t off = be32(d + i * 12);
        if (e->remove.count && hasU32(e->remove.items, e->remove.count, off))
            continue;
        if (keep != i)
            copyBytes(d + keep * 12, d + i * 12, 12);
        ++keep;
    }
    if (keep == count && !e->add.count)
        return;
    uint32_t newCount = keep + e->add.count;
    uint8_t* out = d;
    if (newCount > count)
    {
        out = allocArray<uint8_t>(newCount * 12 + 4);
        copyBytes(out, d, keep * 12);
    }
    uint32_t w = keep;
    for (uint32_t i = 0; i < e->add.count; ++i)
    {
        putBe32(out + w * 12, e->add[i].offset);
        putBe32(out + w * 12 + 4, e->add[i].info);
        putBe32(out + w * 12 + 8, (uint32_t)e->add[i].addend);
        ++w;
    }
    s.data = out;
    s.dataSize = newCount * 12;
    s.dirty = true;
}

uint32_t countRel24(const uint8_t* d, uint32_t size)
{
    uint32_t n = 0;
    for (uint32_t i = 0; i + 12 <= size; i += 12)
        if ((be32(d + i + 4) & 0xFF) == kRelRel24)
            ++n;
    return n;
}

uint32_t fileClass(const RplSection& s)
{
    if (s.type == kShtRplCrcs)
        return 0;
    if (s.type == kShtRplFileinfo)
        return 1;
    bool alloc = (s.flags & kShfAlloc) != 0;
    bool exec = (s.flags & kShfExec) != 0;
    bool write = (s.flags & kShfWrite) != 0;
    if (alloc && write && !exec && s.type != kShtRplImports)
        return 2;
    if (alloc && (s.type == kShtRplExports || s.type == kShtRplImports || !(exec || write)))
        return 3;
    if (exec)
        return 4;
    return 5;
}

uint32_t existingName(Rpl& r, const char* name)
{
    uint32_t idx = ((uint32_t)r.file[0x32] << 8) | r.file[0x33];
    if (idx >= r.sections.count)
        fail("game.rpl has no section name table");
    const uint8_t* d = rplSectionData(r, idx);
    uint32_t size = r.sections[idx].dataSize;
    uint32_t n = textLen(name) + 1;
    for (uint32_t at = 0; at + n <= size; ++at)
        if ((at == 0 || d[at - 1] == 0) && sameBytes(d + at, name, n))
            return at;
    fail("game.rpl's section name table lacks", name);
}

uint32_t addSection(Rpl& r, const char* name, uint32_t type, uint32_t flags, uint32_t addr, uint32_t align, const uint8_t* data,
                    uint32_t size)
{
    RplSection s{};
    s.name = existingName(r, name);
    s.type = type;
    s.flags = flags;
    s.addr = addr;
    s.align = align;
    s.data = (uint8_t*)data;
    s.dataSize = size;
    s.size = size;
    s.loaded = true;
    s.dirty = true;
    r.sections.push(s);
    return r.sections.count - 1;
}

void addRelocs(Rpl& r, const char* name, uint32_t target, const Vec<RplReloc>& relocs)
{
    uint32_t size = relocs.count * 12;
    uint8_t* data = allocArray<uint8_t>(size + 4);
    for (uint32_t i = 0; i < relocs.count; ++i)
    {
        putBe32(data + i * 12, relocs[i].offset);
        putBe32(data + i * 12 + 4, relocs[i].info);
        putBe32(data + i * 12 + 8, (uint32_t)relocs[i].addend);
    }
    uint32_t index = addSection(r, name, kShtRela, 0, 0, 4, data, size);
    r.sections[index].link = r.symtab;
    r.sections[index].info = target;
    r.sections[index].entsize = 12;
}

void addImportStubs(Rpl& r)
{
    uint32_t base = rplStubBase(r);
    uint32_t* stubOf = allocArray<uint32_t>(r.sections[r.symtab].dataSize / 16);
    zeroBytes(stubOf, r.sections[r.symtab].dataSize / 4);
    Vec<RplReloc> relocs;
    for (uint32_t i = 0; i < r.sections.count; ++i)
    {
        RplSection& s = r.sections[i];
        if (s.type != kShtRela || !(r.sections[s.info].flags & kShfExec))
            continue;
        uint8_t* d = rplSectionData(r, i);
        for (uint32_t at = 0; at + 12 <= s.dataSize; at += 12)
        {
            uint32_t from = be32(d + at);
            uint32_t symbol = be32(d + at + 4) >> 8;
            if ((be32(d + at + 4) & 0xFF) != kRelRel24 || !isImport(r, symbol))
                continue;
            if (!stubOf[symbol])
            {
                uint32_t stub = base + relocs.count / 2 * sizeof(kImportStub);
                stubOf[symbol] = stub;
                relocs.push(RplReloc{stub + 2, (symbol << 8) | kRelHa, 0});
                relocs.push(RplReloc{stub + 6, (symbol << 8) | kRelLo, 0});
            }
            if (be32(d + at + 8) || stubOf[symbol] - from >= kBranchRange)
                fail("game.rpl has a system call out of branch range");
            RplReloc call = makeReloc(r, from, kRelRel24, stubOf[symbol]);
            putBe32(d + at + 4, call.info);
            putBe32(d + at + 8, (uint32_t)call.addend);
            s.dirty = true;
        }
    }
    if (!relocs.count)
        return;
    uint32_t size = relocs.count / 2 * sizeof(kImportStub);
    uint8_t* code = allocArray<uint8_t>(size + 4);
    for (uint32_t at = 0; at < size; at += 4)
        putBe32(code + at, kImportStub[at / 4 % 4]);
    addRelocs(r, ".rela.text", addSection(r, ".text", kShtProgbits, kShfAlloc | kShfExec, base, 32, code, size), relocs);
}

uint32_t rplWrite(Rpl& r, uint32_t textBase, uint32_t dataBase, const ImageEdit& e, WriteFn write, void* ctx)
{
    Vec<RelaEdit*> edits;
    for (uint32_t i = 0; i < e.patchCount; ++i)
    {
        const ImagePatch& p = e.patches[i];
        int si = sectionAt(r, p.addr);
        if (si < 0)
            fail("patch outside the game image");
        RplSection& s = r.sections[(uint32_t)si];
        if (s.type == kShtNobits)
            fail("patch inside .bss");
        uint8_t* d = rplSectionData(r, (uint32_t)si);
        putBe32(d + (p.addr - s.addr), p.value);
        s.dirty = true;
        int rs = relaFor(r, (uint32_t)si);
        if (rs >= 0)
        {
            RelaEdit* ed = editFor(edits, rs);
            ed->remove.push(p.addr);
            ed->remove.push(p.addr + 2);
            if (p.pointer)
                ed->add.push(makeReloc(r, p.addr, kRelAddr32, p.value));
        }
        else if (p.pointer)
            fail("patched data has no relocation section");
    }
    for (uint32_t i = 0; i < edits.count; ++i)
        applyRelaEdit(r, edits[i]);

    uint32_t oldCount = r.sections.count;
    uint32_t crcsIndex = oldCount - 2;
    uint8_t* oldCrcs = rplSectionData(r, crcsIndex);
    uint8_t* fi = rplSectionData(r, oldCount - 1);
    RplSection crcs = r.sections[crcsIndex];
    RplSection fileinfo = r.sections[oldCount - 1];
    uint32_t fiSize = fileinfo.dataSize;
    r.sections.count = oldCount - 2;

    uint32_t textIndex = addSection(r, ".text", kShtProgbits, kShfAlloc | kShfExec, textBase, 32, e.text, e.textSize);
    uint32_t dataBytes = e.dataSize ? e.dataSize : 4;
    uint32_t dataIndex = addSection(r, ".data", kShtProgbits, kShfAlloc | kShfWrite, dataBase, 64,
                                    e.dataSize ? e.data : allocArray<uint8_t>(4), dataBytes);
    for (uint32_t pass = 0; pass < 2; ++pass)
    {
        const Link* list = pass == 0 ? e.textLinks : e.dataLinks;
        uint32_t n = pass == 0 ? e.textLinkCount : e.dataLinkCount;
        Vec<RplReloc> relocs;
        for (uint32_t i = 0; i < n; ++i)
        {
            const Link& l = list[i];
            bool half = l.kind == fxAddrHigh || l.kind == fxAddrLow;
            uint8_t type = l.kind == fxAddrHigh ? kRelHa : l.kind == fxAddrLow ? kRelLo : kRelAddr32;
            relocs.push(makeReloc(r, half ? l.at + 2 : l.at, type, l.target));
        }
        addRelocs(r, pass == 0 ? ".rela.text" : ".rela.data", pass == 0 ? textIndex : dataIndex, relocs);
    }
    addImportStubs(r);
    uint32_t newCrcsIndex = r.sections.count;
    r.sections.push(crcs);
    r.sections.push(fileinfo);
    uint32_t total = r.sections.count;

    uint32_t branches = 0;
    uint32_t temp = 0;
    for (uint32_t i = 0; i < total; ++i)
    {
        RplSection& s = r.sections[i];
        if (s.type == kShtRela)
        {
            uint8_t* d = rplSectionData(r, i);
            branches += countRel24(d, s.dataSize);
        }
    }
    uint32_t codeEnd = textBase + e.textSize;
    uint32_t textEnd = alignUp(codeEnd, 16) + 16 * branches;
    uint32_t dataEnd = dataBase + dataBytes;
    if (r.dataEnd > dataEnd)
        dataEnd = r.dataEnd;
    uint8_t* newFi = allocArray<uint8_t>(fiSize + 4);
    copyBytes(newFi, fi, fiSize);
    putBe32(newFi + 4, alignUp(textEnd - kCodeBase, 32));
    putBe32(newFi + 12, alignUp(dataEnd - kDataBase, 0x100));
    for (uint32_t i = 0; i < total; ++i)
    {
        RplSection& s = r.sections[i];
        if (s.addr == 0 && s.type != kShtNull)
        {
            uint32_t size = i == newCrcsIndex ? total * 4 : s.loaded ? s.dataSize : (s.flags & kShfZlib) && s.raw ? be32(s.raw) : s.rawSize;
            temp += size + 128;
        }
    }
    putBe32(newFi + 28, temp);
    RplSection& fis = r.sections[total - 1];
    fis.data = newFi;
    fis.dataSize = fiSize;
    fis.loaded = true;
    fis.dirty = true;

    uint8_t* newCrcs = allocArray<uint8_t>(total * 4 + 4);
    for (uint32_t i = 0; i < total; ++i)
    {
        uint32_t crc = 0;
        RplSection& s = r.sections[i];
        if (i < oldCount - 2 && !s.dirty)
            crc = be32(oldCrcs + i * 4);
        else if (i == newCrcsIndex)
            crc = 0;
        else if (i == total - 1)
            crc = crc32Of(newFi, fiSize);
        else if (s.data && s.dataSize)
            crc = crc32Of(s.data, s.dataSize);
        putBe32(newCrcs + i * 4, crc);
    }
    RplSection& cs = r.sections[newCrcsIndex];
    cs.data = newCrcs;
    cs.dataSize = total * 4;
    cs.loaded = true;
    cs.dirty = true;

    uint32_t headerEnd = 0x40 + total * 40;
    uint32_t at = alignUp(headerEnd, 64);
    for (uint32_t i = 0; i < total; ++i)
        r.sections[i].offset = 0;
    for (uint32_t pass = 0; pass < 6; ++pass)
        for (uint32_t i = 0; i < total; ++i)
        {
            RplSection& s = r.sections[i];
            if (s.type == kShtNobits || (!s.dirty && !s.raw))
                continue;
            uint32_t len = s.dirty ? s.dataSize : s.rawSize;
            if (!len || fileClass(s) != pass)
                continue;
            at = alignUp(at, 64);
            s.offset = at;
            at += len;
        }
    uint32_t size = alignUp(at, 64);
    uint32_t headerSize = alignUp(headerEnd, 64);
    uint8_t* head = allocArray<uint8_t>(headerSize);
    zeroBytes(head, headerSize);
    copyBytes(head, r.file, 52);
    putBe32(head + 0x20, 0x40);
    head[0x30] = (uint8_t)(total >> 8);
    head[0x31] = (uint8_t)total;
    for (uint32_t i = 0; i < total; ++i)
    {
        RplSection& s = r.sections[i];
        uint8_t* h = head + 0x40 + i * 40;
        uint32_t flags = s.flags;
        uint32_t len;
        if (s.type == kShtNobits)
            len = s.size;
        else if (s.dirty)
        {
            flags &= ~kShfZlib;
            len = s.dataSize;
        }
        else
            len = s.rawSize;
        if (s.dirty && (s.flags & kShfAlloc) && s.type != kShtNobits && s.size < s.dataSize)
            s.size = s.dataSize;
        putBe32(h, s.name);
        putBe32(h + 4, s.type);
        putBe32(h + 8, flags);
        putBe32(h + 12, s.addr);
        putBe32(h + 16, s.offset);
        putBe32(h + 20, s.type == kShtNobits ? s.size : len);
        putBe32(h + 24, s.link);
        putBe32(h + 28, s.info);
        putBe32(h + 32, s.align);
        putBe32(h + 36, s.entsize);
    }
    if (!write(ctx, head, headerSize))
        fail("could not write the new game image");
    uint32_t written = headerSize;
    static const uint8_t kZero[64] = {0};
    for (;;)
    {
        RplSection* next = 0;
        for (uint32_t i = 0; i < total; ++i)
        {
            RplSection& s = r.sections[i];
            if (s.type == kShtNobits || !s.offset || s.offset < written)
                continue;
            if (!next || s.offset < next->offset)
                next = &s;
        }
        if (!next)
            break;
        while (written < next->offset)
        {
            uint32_t pad = next->offset - written;
            if (pad > 64)
                pad = 64;
            if (!write(ctx, kZero, pad))
                fail("could not write the new game image");
            written += pad;
        }
        const uint8_t* data = next->dirty ? next->data : next->raw;
        uint32_t len = next->dirty ? next->dataSize : next->rawSize;
        if (!write(ctx, data, len))
            fail("could not write the new game image");
        written += len;
        if (!len)
            break;
    }
    while (written < size)
    {
        uint32_t pad = size - written < 64 ? size - written : 64;
        if (!write(ctx, kZero, pad))
            fail("could not write the new game image");
        written += pad;
    }
    return size;
}

struct RplImage : Image
{
    Rpl rpl;

    const Target& target() const { return wiiuTarget(); }
    bool readInt(uint32_t addr, uint32_t* value) { return rplWordAt(rpl, addr, value); }
    bool readPointer(uint32_t addr, uint32_t* value) { return rplWordAt(rpl, addr, value); }
    void setTextSize(uint32_t) {}
    uint32_t place(uint32_t addr) const { return addr; }

    uint32_t write(const ImageEdit& e, WriteFn write, void* ctx)
    {
        return rplWrite(rpl, textBase, dataBase, e, write, ctx);
    }
};

}

Image* openRpl(const uint8_t* file, uint32_t size, InflateFn inflate)
{
    RplImage* image = new (InArena{}) RplImage();
    rplParse(image->rpl, file, size, inflate);
    image->textBase = rplArcTextBase(image->rpl);
    image->dataBase = rplArcDataBase(image->rpl);
    return image;
}

}
