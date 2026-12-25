#include "c1image.h"
#include "c1target.h"

namespace c1
{

namespace
{

const uint32_t kCodeView = 0x40000000u;
const uint32_t kPage = 0x1000u;
const uint32_t kFrontAlign = 0x10000u;
const uint32_t kHeaderSize = 0x80u;
const uint32_t kStubWords = 19;
const uint32_t kCodeStart = 0x100u;
const uint32_t kModOffset = 0x04u;
const uint32_t kSizeField = 0x18u;
const uint32_t kSegmentFields = 0x20u;
const uint32_t kBssField = 0x38u;
const uint32_t kDynamicRelaSize = 8, kDynamicRelrSize = 35, kDynamicRelr = 36;

struct Segment
{
    uint32_t start;
    uint32_t size;
};

struct SlotWrite
{
    uint32_t addr;
    uint32_t order;
    uint32_t size;
    uint8_t bytes[8];
};

uint32_t alignTo(uint32_t v, uint32_t a)
{
    return (v + a - 1) & ~(a - 1);
}

bool before(const SlotWrite& a, const SlotWrite& b)
{
    return a.addr != b.addr ? a.addr < b.addr : a.order < b.order;
}

void sortWrites(Vec<SlotWrite>& v)
{
    for (uint32_t gap = v.count / 2; gap; gap /= 2)
        for (uint32_t i = gap; i < v.count; ++i)
        {
            SlotWrite held = v[i];
            uint32_t j = i;
            for (; j >= gap && before(held, v[j - gap]); j -= gap)
                v[j] = v[j - gap];
            v[j] = held;
        }
}

class NroImage : public Image
{
public:
    void open(const uint8_t* file, uint32_t size)
    {
        _file = file;
        _size = le32(file + kSizeField);
        for (uint32_t i = 0; i < 3; ++i)
            _segments[i] = Segment{le32(file + kSegmentFields + i * 8), le32(file + kSegmentFields + i * 8 + 4)};
        const Segment& data = _segments[2];
        if (_size > size || _segments[0].start || data.start + data.size != _size || (data.start | _size) % kPage)
            fail("the game's program file has an unexpected layout");
        textBase = kCodeView;
        dataBase = alignTo(_size + le32(file + kBssField), kPage);
        readRelocations();
    }

    const Target& target() const { return switch2Target(); }

    bool readInt(uint32_t addr, uint32_t* value)
    {
        if (addr >= dataBase)
            return false;
        *value = addr + 4 <= _size ? le32(_file + addr) : 0;
        return true;
    }

    bool readPointer(uint32_t addr, uint32_t* value) { return readInt(addr, value); }
    void setTextSize(uint32_t size) { _front = alignTo(kCodeStart + size, kFrontAlign); }

    uint32_t place(uint32_t addr) const
    {
        return addr >= kCodeView ? addr - kCodeView + kCodeStart - _front : addr;
    }

    uint32_t write(const ImageEdit& e, WriteFn write, void* ctx)
    {
        _write = write;
        _context = ctx;
        Vec<SlotWrite> writes;
        Vec<uint32_t> slots;
        for (uint32_t i = 0; i < e.patchCount; ++i)
            addPatch(e.patches[i], i, writes, slots);
        for (uint32_t i = 0; i < e.dataLinkCount; ++i)
            slots.push(e.dataLinks[i].at);
        sortWrites(writes);

        uint32_t table = alignTo(dataBase + e.dataSize, 4);
        uint32_t end = alignTo(table + 4 + slots.count * 4, kPage);
        writeFront(e, table, end);
        writeGame(writes);
        send(e.data, e.dataSize);
        zeros(table - dataBase - e.dataSize);
        uint8_t* offsets = allocArray<uint8_t>(4 + slots.count * 4);
        putLe32(offsets, slots.count);
        for (uint32_t i = 0; i < slots.count; ++i)
            putLe32(offsets + 4 + i * 4, slots[i]);
        send(offsets, 4 + slots.count * 4);
        zeros(end - table - 4 - slots.count * 4);
        return _front + end;
    }

private:
    void mark(uint64_t addr)
    {
        const Segment& data = _segments[2];
        if (addr < data.start || addr + 8 > _size || addr % 8)
            fail("the game relocates memory outside its data");
        uint32_t slot = ((uint32_t)addr - data.start) / 8;
        _relocated[slot / 8] |= (uint8_t)(1u << (slot % 8));
    }

    bool isRelocated(uint32_t addr) const
    {
        const Segment& data = _segments[2];
        if (addr < data.start || addr >= _size)
            return false;
        uint32_t slot = (addr - data.start) / 8;
        return (_relocated[slot / 8] >> (slot % 8)) & 1;
    }

    void readRelocations()
    {
        const Segment& data = _segments[2];
        uint32_t bytes = data.size / 64 + 1;
        _relocated = allocArray<uint8_t>(bytes);
        zeroBytes(_relocated, bytes);
        uint32_t mod = le32(_file + kModOffset);
        if (mod + 8 > _size || !sameBytes(_file + mod, "MOD0", 4))
            fail("the game's program file has no module header");
        uint32_t table = 0, size = 0;
        for (uint32_t at = mod + le32(_file + mod + 4); at + 16 <= _size && le32(_file + at); at += 16)
        {
            uint32_t tag = le32(_file + at), value = le32(_file + at + 8);
            if (tag == kDynamicRelr)
                table = value;
            else if (tag == kDynamicRelrSize)
                size = value;
            else if (tag == kDynamicRelaSize && value)
                fail("the game's program file uses unsupported relocations");
        }
        if (!size || table + size > _size)
            fail("the game's program file has no relocations");
        uint64_t next = 0;
        for (uint32_t at = table; at < table + size; at += 8)
        {
            uint64_t entry = le64(_file + at);
            if (!(entry & 1))
            {
                mark(entry);
                next = entry + 8;
                continue;
            }
            for (uint32_t bit = 1; bit < 64; ++bit)
                if ((entry >> bit) & 1)
                    mark(next + (bit - 1) * 8);
            next += 63 * 8;
        }
    }

    void addPatch(const ImagePatch& p, uint32_t order, Vec<SlotWrite>& writes, Vec<uint32_t>& slots)
    {
        SlotWrite w{p.addr, order, p.pointer ? 8u : 4u, {}};
        if (p.addr + w.size > dataBase)
            fail("patch outside the game image");
        if (p.pointer)
        {
            target().putPointer(w.bytes, p.value);
            if (!isRelocated(p.addr))
            {
                if (p.addr < _segments[2].start)
                    fail("pointer patch inside read-only memory");
                slots.push(p.addr);
            }
        }
        else
            putLe32(w.bytes, p.value);
        writes.push(w);
    }

    void writeStub(uint8_t* at, uint32_t table) const
    {
        const Target& t = target();
        uint32_t base = kHeaderSize - _front;
        const uint32_t words[kStubWords] = {
            0xF100001Fu,
            0xBA411824u,
            0x54000040u,
            t.link(0x14000000u, fxCall, base + 12, 0),
            t.link(0x90000002u, fxAddrHigh, base + 16, table),
            t.link(0x91000042u, fxAddrLow, base + 20, table),
            t.link(0x90000004u, fxAddrHigh, base + 24, 0),
            t.link(0x91000084u, fxAddrLow, base + 28, 0),
            0xB8404443u,
            0x34000103u,
            0xB8404445u,
            0xF8656886u,
            0x8B0400C6u,
            0xF8256886u,
            0x51000463u,
            0x17FFFFFAu,
            0xD503201Fu,
            t.link(0x14000000u, fxCall, base + 68, 0),
            0xD503201Fu};
        for (uint32_t i = 0; i < kStubWords; ++i)
            putLe32(at + i * 4, words[i]);
    }

    void writeFront(const ImageEdit& e, uint32_t table, uint32_t end)
    {
        uint8_t* head = allocArray<uint8_t>(kCodeStart);
        zeroBytes(head, kCodeStart);
        copyBytes(head, _file, kHeaderSize);
        putLe32(head, 0x14000000u | kHeaderSize / 4);
        putLe32(head + kModOffset, le32(_file + kModOffset) + _front);
        putLe32(head + kSizeField, _front + end);
        putLe32(head + kSegmentFields + 4, _front + _segments[0].size);
        putLe32(head + kSegmentFields + 8, _front + _segments[1].start);
        putLe32(head + kSegmentFields + 16, _front + _segments[2].start);
        putLe32(head + kSegmentFields + 20, end - _segments[2].start);
        putLe32(head + kBssField, 0);
        writeStub(head + kHeaderSize, table);
        send(head, kCodeStart);
        send(e.text, e.textSize);
        zeros(_front - kCodeStart - e.textSize);
    }

    void writeGame(const Vec<SlotWrite>& writes)
    {
        uint32_t at = 0;
        for (uint32_t i = 0; i < writes.count; ++i)
        {
            const SlotWrite& w = writes[i];
            if (i + 1 < writes.count && writes[i + 1].addr == w.addr)
                continue;
            if (w.addr < at)
                fail("two patches overlap in the game image");
            copyGame(at, w.addr);
            send(w.bytes, w.size);
            at = w.addr + w.size;
        }
        copyGame(at, dataBase);
    }

    void copyGame(uint32_t from, uint32_t to)
    {
        if (from < _size)
        {
            uint32_t end = to < _size ? to : _size;
            send(_file + from, end - from);
            from = end;
        }
        zeros(to - from);
    }

    void send(const uint8_t* data, uint32_t size)
    {
        if (size && !_write(_context, data, size))
            fail("could not write the new game image");
    }

    void zeros(uint32_t size)
    {
        static const uint8_t kZeros[4096] = {};
        for (; size > sizeof(kZeros); size -= sizeof(kZeros))
            send(kZeros, sizeof(kZeros));
        send(kZeros, size);
    }

    const uint8_t* _file = 0;
    uint32_t _size = 0;
    Segment _segments[3] = {};
    uint8_t* _relocated = 0;
    uint32_t _front = 0;
    WriteFn _write = 0;
    void* _context = 0;
};

}

Image* openNro(const uint8_t* file, uint32_t size)
{
    NroImage* image = new (InArena{}) NroImage();
    image->open(file, size);
    return image;
}

}
