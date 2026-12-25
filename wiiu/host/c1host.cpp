#include "../c1/c1driver.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "diagnostics.h"
#include <chrono>
#include <fstream>
#include <zlib.h>
#include <vector>
#include <string>

static std::vector<uint8_t> readFile(const std::string& path)
{
    std::vector<uint8_t> data;
    FILE* f = fopen(path.c_str(), "rb");
    if (!f)
    {
        fprintf(stderr, "cannot open %s\n", path.c_str());
        exit(2);
    }
    fseek(f, 0, SEEK_END);
    long n = ftell(f);
    fseek(f, 0, SEEK_SET);
    data.resize((size_t)n);
    if (n && fread(data.data(), 1, (size_t)n, f) != (size_t)n)
    {
        fprintf(stderr, "short read on %s\n", path.c_str());
        exit(2);
    }
    fclose(f);
    return data;
}

static int inflateSection(uint8_t* dst, uint32_t dstSize, const uint8_t* src, uint32_t srcSize)
{
    z_stream stream = {};
    stream.next_in = const_cast<Bytef*>(src);
    stream.avail_in = srcSize;
    stream.next_out = dst;
    stream.avail_out = dstSize;
    if (inflateInit(&stream) != Z_OK)
        return 0;
    int status = inflate(&stream, Z_FINISH);
    inflateEnd(&stream);
    return status == Z_STREAM_END && stream.total_out == dstSize;
}

static void traceStage(const char* stage, uint32_t used)
{
    printf("  %-12s %7u KiB\n", stage, used >> 10);
}

static int writeOut(void* ctx, const uint8_t* data, uint32_t size)
{
    return !ctx || fwrite(data, 1, size, (FILE*)ctx) == size;
}

static void listMethod(void* ctx, const char* name, uint32_t address, uint32_t size)
{
    fprintf((FILE*)ctx, "%08x %6x %s\n", address, size, name);
}

static uint64_t ticksNow()
{
    using namespace std::chrono;
    return duration_cast<nanoseconds>(steady_clock::now().time_since_epoch()).count();
}

int main(int argc, char** argv)
{
    bool check = argc > 1 && strcmp(argv[1], "--check") == 0;
    if ((check && argc != 5) || (!check && argc < 5))
    {
        fprintf(stderr, "usage: c1host <arc dir> <game program> <woven.dll> <out program>\n"
                        "       c1host --check <arc dir> <game program> <woven.dll>\n");
        return 2;
    }
    std::string arc = argv[check ? 2 : 1];
    std::vector<uint8_t> program = readFile(argv[check ? 3 : 2]);
    std::string woven = argv[check ? 4 : 3];
    std::vector<uint8_t> game = readFile(woven);
    std::vector<uint8_t> map = readFile(arc + "/game.arcmap");
    std::vector<uint8_t> core = readFile(arc + "/System.Private.CoreLib.dll");

    std::vector<std::string> names;
    std::vector<std::vector<uint8_t>> frameworks;
    {
        const char* p = (const char*)map.data();
        const char* end = p + map.size();
        while (p < end)
        {
            const char* line = p;
            while (p < end && *p != '\n')
                ++p;
            std::string s(line, (size_t)(p - line));
            if (p < end)
                ++p;
            if (s.size() > 2 && s[0] == 'A' && s[1] == ' ')
            {
                size_t sp = s.find(' ', 2);
                std::string id = s.substr(2, sp - 2);
                std::string file = s.substr(sp + 1);
                if (id == "G" || id == "C")
                    continue;
                names.push_back(file);
                frameworks.push_back(readFile(arc + "/" + file));
            }
        }
    }
    std::vector<const uint8_t*> fwPtr;
    std::vector<uint32_t> fwSize;
    std::vector<const char*> fwName;
    for (size_t i = 0; i < frameworks.size(); ++i)
    {
        fwPtr.push_back(frameworks[i].data());
        fwSize.push_back((uint32_t)frameworks[i].size());
        fwName.push_back(names[i].c_str());
    }

    std::vector<uint32_t> changed;
    {
        std::vector<uint8_t> text = readFile(woven + ".changed");
        text.push_back(0);
        char* p = (char*)text.data();
        while (*p)
        {
            char* e;
            unsigned long v = strtoul(p, &e, 10);
            if (e == p)
            {
                ++p;
                continue;
            }
            changed.push_back((uint32_t)v);
            p = e;
        }
    }
    std::vector<std::vector<uint8_t>> mods;
    std::vector<std::string> ids;
    std::ifstream index(woven + ".mods");
    if (index)
    {
        std::string id;
        while (std::getline(index, id))
        {
            if (!id.empty() && id.back() == '\r')
                id.pop_back();
            mods.push_back(readFile(woven + ".mod" + std::to_string(ids.size())));
            ids.push_back(id);
        }
        if (!index.eof())
        {
            fprintf(stderr, "cannot read %s.mods\n", woven.c_str());
            return 2;
        }
    }
    else
    {
        for (int i = 0;; ++i)
        {
            std::string path = woven + ".mod" + std::to_string(i);
            if (!std::ifstream(path))
                break;
            mods.push_back(readFile(path));
        }
    }
    std::vector<const uint8_t*> modPtr;
    std::vector<uint32_t> modSize;
    for (size_t i = 0; i < mods.size(); ++i)
    {
        modPtr.push_back(mods[i].data());
        modSize.push_back((uint32_t)mods[i].size());
    }

    uint32_t memorySize = 768u << 20;
    void* memory = malloc(memorySize);
    C1Input in = {};
    in.game = game.data();
    in.gameSize = (uint32_t)game.size();
    in.core = core.data();
    in.coreSize = (uint32_t)core.size();
    in.framework = fwPtr.data();
    in.frameworkSizes = fwSize.data();
    in.frameworkNames = fwName.data();
    in.frameworkCount = (uint32_t)fwPtr.size();
    in.mods = modPtr.data();
    in.modSizes = modSize.data();
    in.modCount = (uint32_t)modPtr.size();
    in.changed = changed.data();
    in.changedCount = (uint32_t)changed.size();
    in.map = (const char*)map.data();
    in.mapSize = (uint32_t)map.size();
    in.program = program.data();
    in.programSize = (uint32_t)program.size();
    in.inflate = inflateSection;
    in.memory = memory;
    in.memorySize = memorySize;
    in.ticks = ticksNow;
    in.trace = traceStage;
    CallDiagnostics diagnostics(ids, woven);
    in.diagnostics = &diagnostics;
    FILE* f = check ? nullptr : fopen(argv[4], "wb");
    if (!check && !f)
    {
        fprintf(stderr, "cannot create %s\n", argv[4]);
        return 2;
    }
    in.write = writeOut;
    FILE* listing = check ? nullptr : fopen((std::string(argv[4]) + ".map").c_str(), "w");
    in.listing = listing ? listMethod : 0;
    in.listingContext = listing;
    in.writeContext = f;
    static C1Output out;
    int ok = c1Compile(in, out);
    if (f)
        fclose(f);
    if (listing)
        fclose(listing);
    if (!ok)
    {
        if (!check)
            remove(argv[4]);
        const char* source =
            out.errorMod >= 0 && static_cast<size_t>(out.errorMod) < ids.size() ? ids[out.errorMod].c_str() : CallDiagnostics::console();
        fprintf(stderr, "%s : error ARC002: %s\n", source, out.error);
        fprintf(stderr, "peak memory %u\n", out.peakMemory);
        return 1;
    }
    diagnostics.report();
    printf("replaced %u, compiled %u methods (%u IL bytes) to %u code bytes, %u data bytes, %u patches\n", out.replaced, out.methods,
           out.ilBytes, out.codeBytes, out.dataBytes, out.patches);
    printf("setup %.1f ms, compile %.1f ms, write %.1f ms, peak memory %u KiB\n", out.ticksSetup / 1e6, out.ticksCompile / 1e6,
           out.ticksWrite / 1e6, out.peakMemory >> 10);
    printf("arena after setup %u KiB, after compile %u KiB, output %u KiB\n", out.memorySetup >> 10, out.memoryCompile >> 10, out.programSize >> 10);
    return 0;
}
