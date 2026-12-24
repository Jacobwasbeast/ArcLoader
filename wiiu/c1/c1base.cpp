#include "c1base.h"
#include "c1driver.h"

namespace c1
{

Arena* gArena;
static Map sInterned;

static void notePeak(Arena& a)
{
    if (a.used + a.scratch > a.peak)
        a.peak = a.used + a.scratch;
}

void* arenaAlloc(Arena& a, uint32_t size, uint32_t align)
{
    uint32_t at = (a.used + align - 1) & ~(align - 1);
    if (at + size > a.size - a.scratch || at + size < at)
        failf("compiler memory exhausted, wanted", size);
    a.used = at + size;
    notePeak(a);
    zeroBytes(a.base + at, size);
    return a.base + at;
}

void* arenaScratch(Arena& a, uint32_t size, uint32_t align)
{
    uint32_t end = a.size - a.scratch;
    uint32_t at = (end - size) & ~(align - 1);
    if (size > end || at < a.used)
        failf("compiler memory exhausted, wanted", size);
    a.scratch = a.size - at;
    notePeak(a);
    zeroBytes(a.base + at, size);
    return a.base + at;
}

void copyBytes(void* out, const void* in, uint32_t n)
{
    uint8_t* o = (uint8_t*)out;
    const uint8_t* s = (const uint8_t*)in;
    if (((uintptr_t)o & 3) == 0 && ((uintptr_t)s & 3) == 0)
    {
        while (n >= 4)
        {
            *(uint32_t*)o = *(const uint32_t*)s;
            o += 4;
            s += 4;
            n -= 4;
        }
    }
    while (n--)
        *o++ = *s++;
}

void zeroBytes(void* out, uint32_t n)
{
    uint8_t* o = (uint8_t*)out;
    while (n && ((uintptr_t)o & 3))
    {
        *o++ = 0;
        --n;
    }
    while (n >= 4)
    {
        *(uint32_t*)o = 0;
        o += 4;
        n -= 4;
    }
    while (n--)
        *o++ = 0;
}

bool sameBytes(const void* a, const void* b, uint32_t n)
{
    const uint8_t* x = (const uint8_t*)a;
    const uint8_t* y = (const uint8_t*)b;
    for (uint32_t i = 0; i < n; ++i)
        if (x[i] != y[i])
            return false;
    return true;
}

uint32_t textLen(const char* s)
{
    uint32_t n = 0;
    while (s[n])
        ++n;
    return n;
}

bool sameText(const char* a, const char* b)
{
    if (a == b)
        return true;
    while (*a && *a == *b)
    {
        ++a;
        ++b;
    }
    return *a == *b;
}

uint32_t hashBytes(const void* data, uint32_t n)
{
    const uint8_t* p = (const uint8_t*)data;
    uint32_t h = 2166136261u;
    for (uint32_t i = 0; i < n; ++i)
        h = (h ^ p[i]) * 16777619u;
    return h;
}

const char* internText(const char* s, uint32_t n)
{
    void* found = sInterned.getN(s, n);
    if (found)
        return (const char*)found;
    char* copy = (char*)alloc(n + 1, 1);
    copyBytes(copy, s, n);
    copy[n] = 0;
    sInterned.put(copy, copy);
    return copy;
}

const char* internText(const char* s)
{
    return internText(s, textLen(s));
}

void resetInterned()
{
    sInterned = Map();
}

void Text::reserve(uint32_t n)
{
    if (n + 1 <= capacity)
        return;
    uint32_t c = capacity ? capacity * 2 : 64;
    while (c < n + 1)
        c *= 2;
    char* fresh = (char*)alloc(c, 1);
    if (length)
        copyBytes(fresh, data, length);
    fresh[length] = 0;
    data = fresh;
    capacity = c;
}

void Text::add(const char* s, uint32_t n)
{
    reserve(length + n);
    copyBytes(data + length, s, n);
    length += n;
    data[length] = 0;
}

void Text::add(const char* s)
{
    add(s, textLen(s));
}

void Text::addChar(char c)
{
    add(&c, 1);
}

void Text::addU32(uint32_t v)
{
    char buf[12];
    int n = 0;
    do
    {
        buf[n++] = (char)('0' + v % 10);
        v /= 10;
    } while (v);
    while (n)
        addChar(buf[--n]);
}

void Text::addI32(int32_t v)
{
    if (v < 0)
    {
        addChar('-');
        addU32(0u - (uint32_t)v);
    }
    else
        addU32((uint32_t)v);
}

void Text::addHex(uint32_t v, int digits)
{
    static const char kHex[] = "0123456789abcdef";
    if (digits <= 0)
    {
        digits = 1;
        while (digits < 8 && (v >> (digits * 4)))
            ++digits;
    }
    for (int i = digits - 1; i >= 0; --i)
        addChar(kHex[(v >> (i * 4)) & 15]);
}

void* Map::get(const char* key) const
{
    return getN(key, textLen(key));
}

void* Map::getN(const char* key, uint32_t n) const
{
    if (!capacity)
        return 0;
    uint32_t h = hashBytes(key, n);
    uint32_t mask = capacity - 1;
    for (uint32_t i = h & mask;; i = (i + 1) & mask)
    {
        const Slot& s = slots[i];
        if (!s.key)
            return 0;
        if (s.hash == h && sameBytes(s.key, key, n) && s.key[n] == 0)
            return s.value;
    }
}

void Map::reserve(uint32_t n)
{
    uint32_t c = 64;
    while (c < n * 2 + 2)
        c *= 2;
    if (c <= capacity)
        return;
    Slot* old = slots;
    uint32_t oldCap = capacity;
    slots = allocArray<Slot>(c);
    capacity = c;
    count = 0;
    for (uint32_t i = 0; i < oldCap; ++i)
        if (old[i].key)
            put(old[i].key, old[i].value);
}

void Map::put(const char* key, void* value)
{
    if ((count + 1) * 2 > capacity)
    {
        uint32_t c = capacity ? capacity * 2 : 64;
        Slot* old = slots;
        uint32_t oldCap = capacity;
        slots = allocArray<Slot>(c);
        capacity = c;
        count = 0;
        for (uint32_t i = 0; i < oldCap; ++i)
            if (old[i].key)
                put(old[i].key, old[i].value);
    }
    uint32_t h = hashBytes(key, textLen(key));
    uint32_t mask = capacity - 1;
    for (uint32_t i = h & mask;; i = (i + 1) & mask)
    {
        Slot& s = slots[i];
        if (!s.key)
        {
            s.key = key;
            s.hash = h;
            s.value = value;
            ++count;
            return;
        }
        if (s.hash == h && sameText(s.key, key))
        {
            s.value = value;
            return;
        }
    }
}

void* IntMap::get(uint32_t key) const
{
    if (!capacity)
        return 0;
    uint32_t mask = capacity - 1;
    for (uint32_t i = (key * 2654435761u) & mask;; i = (i + 1) & mask)
    {
        const Slot& s = slots[i];
        if (!s.used)
            return 0;
        if (s.key == key)
            return s.value;
    }
}

void IntMap::put(uint32_t key, void* value)
{
    if ((count + 1) * 2 > capacity)
    {
        uint32_t c = capacity ? capacity * 2 : 64;
        Slot* old = slots;
        uint32_t oldCap = capacity;
        slots = allocArray<Slot>(c);
        capacity = c;
        count = 0;
        for (uint32_t i = 0; i < oldCap; ++i)
            if (old[i].used)
                put(old[i].key, old[i].value);
    }
    uint32_t mask = capacity - 1;
    for (uint32_t i = (key * 2654435761u) & mask;; i = (i + 1) & mask)
    {
        Slot& s = slots[i];
        if (!s.used)
        {
            s.used = 1;
            s.key = key;
            s.value = value;
            ++count;
            return;
        }
        if (s.key == key)
        {
            s.value = value;
            return;
        }
    }
}

}
