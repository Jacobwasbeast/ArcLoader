#pragma once
#include <stddef.h>
#include <stdint.h>

namespace c1
{

struct Arena
{
    uint8_t* base;
    uint32_t size;
    uint32_t used;
    uint32_t scratch;
    uint32_t peak;
};

[[noreturn]] void fail(const char* what, const char* detail = 0);
[[noreturn]] void failf(const char* what, uint32_t value);

void* arenaAlloc(Arena& a, uint32_t size, uint32_t align = 8);
void* arenaScratch(Arena& a, uint32_t size, uint32_t align = 8);

extern Arena* gArena;

inline void* alloc(uint32_t size, uint32_t align = 8)
{
    return arenaAlloc(*gArena, size, align);
}

template <class T>
T* allocArray(uint32_t count)
{
    return (T*)alloc(count * (uint32_t)sizeof(T), alignof(T) < 4 ? 4 : (uint32_t)alignof(T));
}

template <class T>
T* scratchArray(uint32_t count)
{
    return (T*)arenaScratch(*gArena, count * (uint32_t)sizeof(T), alignof(T) < 4 ? 4 : (uint32_t)alignof(T));
}

inline void clearScratch()
{
    gArena->scratch = 0;
}

void copyBytes(void* out, const void* in, uint32_t n);
void zeroBytes(void* out, uint32_t n);
bool sameBytes(const void* a, const void* b, uint32_t n);
uint32_t textLen(const char* s);
bool sameText(const char* a, const char* b);
uint32_t hashBytes(const void* data, uint32_t n);
const char* internText(const char* s, uint32_t n);
const char* internText(const char* s);

template <class T, T* (*Allocate)(uint32_t) = allocArray<T>>
struct Vec
{
    T* items = 0;
    uint32_t count = 0;
    uint32_t capacity = 0;

    void reserve(uint32_t n)
    {
        if (n <= capacity)
            return;
        uint32_t c = capacity ? capacity * 2 : 8;
        while (c < n)
            c *= 2;
        T* fresh = Allocate(c);
        if (count)
            copyBytes(fresh, items, count * (uint32_t)sizeof(T));
        items = fresh;
        capacity = c;
    }

    T& push(const T& v)
    {
        if (count == capacity)
            reserve(count + 1);
        items[count] = v;
        return items[count++];
    }

    T& operator[](uint32_t i) { return items[i]; }
    const T& operator[](uint32_t i) const { return items[i]; }
    T& back() { return items[count - 1]; }
    T pop() { return items[--count]; }
    void clear() { count = 0; }
};

template <class T>
using ScratchVec = Vec<T, scratchArray<T>>;

struct Text
{
    char* data;
    uint32_t length;
    uint32_t capacity;
    char local[120];

    Text() : data(local), length(0), capacity(sizeof(local)) { local[0] = 0; }
    Text(const Text& o) : data(local), length(0), capacity(sizeof(local))
    {
        local[0] = 0;
        add(o.data, o.length);
    }
    Text& operator=(const Text& o)
    {
        if (this != &o)
        {
            length = 0;
            data[0] = 0;
            add(o.data, o.length);
        }
        return *this;
    }

    void reserve(uint32_t n);
    void add(const char* s);
    void add(const char* s, uint32_t n);
    void addChar(char c);
    void addU32(uint32_t v);
    void addI32(int32_t v);
    void addHex(uint32_t v, int digits = 8);
    const char* intern() const { return internText(data ? data : "", length); }
    void clear() { length = 0; if (data) data[0] = 0; }
};

struct Map
{
    struct Slot
    {
        const char* key;
        uint32_t hash;
        void* value;
    };
    Slot* slots = 0;
    uint32_t capacity = 0;
    uint32_t count = 0;

    void* get(const char* key) const;
    void* getN(const char* key, uint32_t n) const;
    void put(const char* key, void* value);
    void reserve(uint32_t n);
};

void resetInterned();

struct IntMap
{
    struct Slot
    {
        uint32_t key;
        uint32_t used;
        void* value;
    };
    Slot* slots = 0;
    uint32_t capacity = 0;
    uint32_t count = 0;

    void* get(uint32_t key) const;
    void put(uint32_t key, void* value);
};

inline uint32_t be32(const uint8_t* p) { return ((uint32_t)p[0] << 24) | ((uint32_t)p[1] << 16) | ((uint32_t)p[2] << 8) | p[3]; }
inline uint32_t le32(const uint8_t* p) { return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24); }
inline uint32_t le16(const uint8_t* p) { return (uint32_t)p[0] | ((uint32_t)p[1] << 8); }
inline uint64_t le64(const uint8_t* p) { return (uint64_t)le32(p) | ((uint64_t)le32(p + 4) << 32); }
inline void putBe32(uint8_t* p, uint32_t v) { p[0] = (uint8_t)(v >> 24); p[1] = (uint8_t)(v >> 16); p[2] = (uint8_t)(v >> 8); p[3] = (uint8_t)v; }
inline void putLe32(uint8_t* p, uint32_t v) { p[0] = (uint8_t)v; p[1] = (uint8_t)(v >> 8); p[2] = (uint8_t)(v >> 16); p[3] = (uint8_t)(v >> 24); }
inline void putLe16(uint8_t* p, uint32_t v) { p[0] = (uint8_t)v; p[1] = (uint8_t)(v >> 8); }
inline void putBe16(uint8_t* p, uint32_t v) { p[0] = (uint8_t)(v >> 8); p[1] = (uint8_t)v; }

struct InArena
{
};

}

inline void* operator new(size_t size, c1::InArena)
{
    return c1::alloc((uint32_t)size);
}
