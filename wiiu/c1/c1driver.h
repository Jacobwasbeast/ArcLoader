#pragma once
#include <stdint.h>

typedef int (*C1Inflate)(uint8_t* dst, uint32_t dstSize, const uint8_t* src, uint32_t srcSize);

namespace c1
{
struct Diagnostics;
}

struct C1Input
{
    const uint8_t* game;
    uint32_t gameSize;
    const uint8_t* core;
    uint32_t coreSize;
    const uint8_t* const* framework;
    const uint32_t* frameworkSizes;
    const char* const* frameworkNames;
    uint32_t frameworkCount;
    const uint8_t* const* mods;
    const uint32_t* modSizes;
    uint32_t modCount;
    const uint32_t* changed;
    uint32_t changedCount;
    const char* map;
    uint32_t mapSize;
    const uint8_t* program;
    uint32_t programSize;
    C1Inflate inflate;
    void* memory;
    uint32_t memorySize;
    uint64_t (*ticks)(void);
    void (*trace)(const char* stage, uint32_t arenaUsed);
    int (*write)(void* ctx, const uint8_t* data, uint32_t size);
    void (*listing)(void* ctx, const char* name, uint32_t address, uint32_t size, int32_t mod);
    void* listingContext;
    void* writeContext;
    c1::Diagnostics* diagnostics;
    void (*progress)(void* ctx, uint32_t done, uint32_t total, int32_t mod);
    void* progressContext;
};

struct C1Output
{
    int ok;
    char error[2048];
    int32_t errorMod;
    uint32_t programSize;
    uint32_t methods;
    uint32_t ilBytes;
    uint32_t codeBytes;
    uint32_t dataBytes;
    uint32_t patches;
    uint32_t replaced;
    uint32_t peakMemory;
    uint32_t memorySetup;
    uint32_t memoryCompile;
    uint64_t ticksSetup;
    uint64_t ticksCompile;
    uint64_t ticksWrite;
};

const uint32_t kC1ProgramHead = 0x80;

uint32_t c1ProgramSize(const uint8_t* head, uint32_t fileSize);
int c1Compile(const C1Input& in, C1Output& out);
