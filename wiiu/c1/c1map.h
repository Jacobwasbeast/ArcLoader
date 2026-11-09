#pragma once
#include "c1base.h"

namespace c1
{

enum MapTypeFlags
{
    mtValue = 1,
    mtInterface = 2,
    mtInstantiated = 4,
    mtCctor = 8,
    mtRtType = 32
};

enum MapMethodFlags
{
    mmInline = 1,
    mmVirtual = 2,
    mmCode = 4,
    mmRtNative = 8,
    mmCafe = 16,
    mmStub = 32
};

struct MapType
{
    uint32_t flags;
    uint32_t size;
    uint32_t rt;
    uint32_t vt;
    uint32_t vtLen;
    int32_t slots;
    const char* base;
};

struct MapMethod
{
    const char* key;
    uint32_t addr;
    uint32_t flags;
    uint32_t index;
    Vec<uint32_t>* inlinedInto;
};

struct MapCctor
{
    uint32_t state;
    const char* method;
};

struct MapThreadStatic
{
    bool raw;
    uint32_t index;
};

struct ArcMap
{
    const char* buildHash;
    Vec<const char*> asmIds;
    Vec<const char*> asmFiles;
    Map runtime;
    Map layout;
    Map types;
    Map fields;
    Map statics;
    Map threadStatics;
    Map cctors;
    Map singletons;
    Map arrays;
    Map methods;
    Vec<MapMethod*> methodList;
    Map swaps;
    Map patches;
    Map calledSlots;
    Map calledIface;
    uint32_t textStart;
    uint32_t textEnd;
};

void parseArcMap(ArcMap& m, const char* text, uint32_t size);
uint32_t mapRuntime(const ArcMap& m, const char* name);
uint32_t mapLayout(const ArcMap& m, const char* name);
const char* memberKey(const char* typeKey, uint32_t token);
bool mapHasSlot(const Map& m, const char* key, uint32_t slot);

}
