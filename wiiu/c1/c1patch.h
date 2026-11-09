#pragma once
#include "c1base.h"

namespace c1
{

typedef int (*InflateFn)(uint8_t* dst, uint32_t dstSize, const uint8_t* src, uint32_t srcSize);
typedef int (*WriteFn)(void* ctx, const uint8_t* data, uint32_t size);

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
    uint32_t codeEnd;
    uint32_t dataEnd;
    uint32_t textSize;
    uint32_t dataSize;
};

enum { kRelAddr32 = 1, kRelLo = 4, kRelHi = 5, kRelHa = 6, kRelRel24 = 10 };

struct NewReloc
{
    uint32_t at;
    uint8_t type;
    uint32_t target;
};

struct WordPatch
{
    uint32_t addr;
    uint32_t value;
    bool reloc;
    uint32_t target;
};

struct RplEdit
{
    const uint8_t* text;
    uint32_t textSize;
    uint32_t textBase;
    const NewReloc* textRelocs;
    uint32_t textRelocCount;
    const uint8_t* data;
    uint32_t dataSize;
    uint32_t dataBase;
    const NewReloc* dataRelocs;
    uint32_t dataRelocCount;
    const WordPatch* patches;
    uint32_t patchCount;
};

void rplParse(Rpl& r, const uint8_t* file, uint32_t size, InflateFn inflate);
uint8_t* rplSectionData(Rpl& r, uint32_t index);
bool rplWordAt(Rpl& r, uint32_t addr, uint32_t* value);
uint32_t rplArcTextBase(const Rpl& r);
uint32_t rplArcDataBase(const Rpl& r);
uint32_t rplWrite(Rpl& r, const RplEdit& e, WriteFn write, void* ctx);
uint32_t crc32Of(const uint8_t* p, uint32_t n);

}
