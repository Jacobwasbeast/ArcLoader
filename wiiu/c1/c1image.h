#pragma once
#include "c1base.h"

namespace c1
{

typedef int (*InflateFn)(uint8_t* dst, uint32_t dstSize, const uint8_t* src, uint32_t srcSize);
typedef int (*WriteFn)(void* ctx, const uint8_t* data, uint32_t size);

struct Target;

enum LinkKind : uint8_t
{
    fxCall,
    fxAddrHigh,
    fxAddrLow,
    fxPointer
};

struct Link
{
    uint32_t at;
    LinkKind kind;
    uint32_t target;
};

struct ImagePatch
{
    uint32_t addr;
    uint32_t value;
    bool pointer;
};

struct ImageEdit
{
    const uint8_t* text;
    uint32_t textSize;
    const Link* textLinks;
    uint32_t textLinkCount;
    const uint8_t* data;
    uint32_t dataSize;
    const Link* dataLinks;
    uint32_t dataLinkCount;
    const ImagePatch* patches;
    uint32_t patchCount;
};

struct Image
{
    uint32_t textBase;
    uint32_t dataBase;

    virtual const Target& target() const = 0;
    virtual bool readInt(uint32_t addr, uint32_t* value) = 0;
    virtual bool readPointer(uint32_t addr, uint32_t* value) = 0;
    virtual void setTextSize(uint32_t size) = 0;
    virtual uint32_t place(uint32_t addr) const = 0;
    virtual uint32_t write(const ImageEdit& e, WriteFn write, void* ctx) = 0;
};

Image* openRpl(const uint8_t* file, uint32_t size, InflateFn inflate);
Image* openNro(const uint8_t* file, uint32_t size);
Image* openImage(const uint8_t* file, uint32_t size, InflateFn inflate);

}
