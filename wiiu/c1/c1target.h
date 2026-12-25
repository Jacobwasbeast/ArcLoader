#pragma once
#include "c1impl.h"

namespace c1
{

static const uint32_t kBoxData = 8;

struct ArgSrc
{
    SType s;
    uint32_t off;
    Type* declared;
};

struct RtLayout
{
    uint32_t base;
    uint32_t elem;
    uint32_t elemSize;
    uint32_t vtable;
    uint32_t flags;
    uint32_t instance;
    uint32_t refCount;
    uint32_t refs;
    uint32_t ifaceCount;
    uint32_t ifaces;
    uint32_t name;
    uint32_t allCount;
    uint32_t all;
    uint32_t size;
};

enum Fence : uint8_t { fnLoad, fnStore, fnPublish, fnFull };

enum Reg : uint32_t
{
    rTemp = 0,
    rFrame = 1,
    rArg0 = 3,
    rArg1 = 4,
    rArg2 = 5,
    rArg3 = 6,
    rArg4 = 7,
    rBase = 11,
    rCall = 12
};

struct Target
{
    const char* name = 0;
    uint32_t pointerSize = 0;
    uint32_t arrayLength = 0;
    uint32_t arrayData = 0;
    uint32_t tryFrameSize = 0;
    uint32_t outStart = 0;
    uint32_t frameSave = 0;
    uint32_t ehSave = 0;
    uint32_t resultSize = 0;
    uint32_t argSave = 0;
    int32_t jumpRange = 0;
    uint32_t farJumpWords = 0;
    bool bigEndian = false;
    RtLayout rt = {};

    bool isLong(SK k) const { return k == skI8 || (pointerSize == 8 && (k == skRef || k == skPtr)); }
    void putChar(uint8_t* p, uint16_t v) const { bigEndian ? putBe16(p, v) : putLe16(p, v); }
    void putInt(uint8_t* p, uint32_t v) const { bigEndian ? putBe32(p, v) : putLe32(p, v); }

    void putPointer(uint8_t* p, uint32_t v) const
    {
        putInt(p, v);
        if (pointerSize == 8)
            putInt(p + 4, (uint32_t)((int32_t)v >> 31));
    }

    bool canJump(uint32_t from, uint32_t to) const
    {
        int32_t bytes = (int32_t)(to - from);
        return bytes >= -jumpRange && bytes < jumpRange;
    }

    uint32_t lowHalf(SK k) const { return bigEndian && k == skI8 ? 4 : 0; }

    virtual uint32_t jumpWord() const = 0;
    virtual uint32_t patchJump(uint32_t word, int32_t bytes) const = 0;
    virtual uint32_t link(uint32_t word, LinkKind kind, uint32_t here, uint32_t to) const = 0;
    virtual uint32_t emptyWord() const = 0;
    virtual void farJump(Compiler& c, uint32_t at, uint32_t addr, Method* m) const = 0;
    virtual void skipIf(G& g, Cond cond, bool whenTrue, uint32_t words) const = 0;
    virtual void call(G& g, uint32_t addr, Method* m) const = 0;
    virtual void callRegister(G& g, uint32_t reg) const = 0;
    virtual void callVariadic(G& g, uint32_t addr) const = 0;
    virtual void trap(G& g) const = 0;

    virtual void constant(G& g, uint32_t reg, int32_t value) const = 0;
    virtual void address(G& g, uint32_t reg, uint32_t addr, Method* m) const = 0;
    virtual void addImm(G& g, uint32_t rt, uint32_t ra, int32_t value) const = 0;
    virtual void move(G& g, uint32_t to, uint32_t from) const = 0;
    virtual void threadBase(G& g, uint32_t reg) const = 0;
    virtual void fence(G& g, Fence kind) const = 0;

    virtual void loadInt(G& g, uint32_t reg, int32_t off, uint32_t base = rFrame) const = 0;
    virtual void storeInt(G& g, uint32_t reg, int32_t off, uint32_t base = rFrame) const = 0;
    virtual void loadPointer(G& g, uint32_t reg, int32_t off, uint32_t base = rFrame) const = 0;
    virtual void storePointer(G& g, uint32_t reg, int32_t off, uint32_t base = rFrame) const = 0;
    virtual void loadState(G& g, uint32_t reg, uint32_t base) const = 0;
    virtual void loadByte(G& g, uint32_t reg, int32_t off, uint32_t base) const = 0;
    virtual void storeSmall(G& g, uint32_t size, uint32_t reg, int32_t off, uint32_t base) const = 0;
    virtual void storeLongConstant(G& g, uint32_t dst, uint64_t bits) const = 0;
    virtual void loadPrimitive(G& g, Type* t, uint32_t base, int32_t off, uint32_t dst) const = 0;
    virtual void storePrimitive(G& g, Type* t, SK from, uint32_t src, uint32_t base, int32_t off) const = 0;
    virtual void loadFloat(G& g, SK from, uint32_t src, uint32_t f, SK as) const = 0;
    virtual void storeFloat(G& g, SK as, uint32_t f, uint32_t dst) const = 0;
    virtual void copySmall(G& g, uint32_t dstReg, int32_t dstOff, uint32_t srcReg, int32_t srcOff, uint32_t size) const = 0;
    virtual void zeroSmall(G& g, uint32_t dstReg, int32_t dstOff, uint32_t size) const = 0;
    virtual void cardMark(G& g, uint32_t reg) const = 0;

    virtual void narrow(G& g, Prim p, uint32_t reg) const = 0;
    virtual void compareConstant(G& g, uint32_t reg, int32_t value) const = 0;
    virtual void compareNull(G& g, uint32_t reg) const = 0;
    virtual void compareInts(G& g, uint32_t a, uint32_t b, bool isUnsigned) const = 0;
    virtual void comparePointers(G& g, uint32_t a, uint32_t b) const = 0;
    virtual void compareLongs(G& g, const SType& a, uint32_t sa, const SType& b, uint32_t sb, bool isUnsigned) const = 0;
    virtual Cond compareFloats(G& g, const SType& a, uint32_t sa, const SType& b, uint32_t sb, Cond c, bool unordered) const = 0;
    virtual void testLong(G& g, uint32_t src) const = 0;
    virtual void boolResult(G& g, Cond c, uint32_t dst) const = 0;

    virtual void arithFloat(G& g, uint32_t op, SK k, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const = 0;
    virtual void arithLong(G& g, uint32_t op, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const = 0;
    virtual void arithInt(G& g, uint32_t op, uint32_t sa, uint32_t sb) const = 0;
    virtual void checkedLong(G& g, uint32_t op, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const = 0;
    virtual void checkedInt(G& g, uint32_t op, uint32_t sa, uint32_t sb) const = 0;
    virtual void unary(G& g, uint32_t op, SK k, uint32_t slot) const = 0;
    virtual void absolute(G& g, SK k, uint32_t slot) const = 0;
    virtual void toFloat(G& g, Prim to, bool srcUnsigned, const SType& a, uint32_t slot) const = 0;
    virtual void toLong(G& g, uint32_t op, Prim to, bool checked, bool srcUnsigned, const SType& a, uint32_t slot) const = 0;
    virtual void toInt(G& g, Prim to, bool checked, bool srcUnsigned, const SType& a, uint32_t slot) const = 0;
    virtual void hashPrimitive(G& g, Prim p, uint32_t src, uint32_t dst) const = 0;
    virtual void swapBytes(G& g, Prim p, uint32_t slot) const = 0;

    virtual void elementAddress(G& g, uint32_t elemSize) const = 0;
    virtual void loadChar(G& g, uint32_t chars) const = 0;
    virtual void scalePointer(G& g, uint32_t size, SK index, uint32_t slot, uint32_t indexSlot, bool subtract) const = 0;
    virtual void subtractPointers(G& g) const = 0;

    virtual bool returnsByAddress(Type* t) const = 0;
    virtual uint32_t thisRegister(bool hiddenRet) const = 0;
    virtual void enterFrame(G& g, uint32_t frameSize) const = 0;
    virtual void saveRegisters(G& g) const = 0;
    virtual void restoreRegisters(G& g) const = 0;
    virtual void leaveFrame(G& g) const = 0;
    virtual void spillArgs(G& g, bool widen) const = 0;
    virtual void marshal(G& g, ArgSrc* src, uint32_t count, bool hiddenRet, uint32_t retTemp) const = 0;
    virtual void storeResult(G& g, Type* ret, uint32_t dst) const = 0;
    virtual void loadReturn(G& g, SType v, uint32_t src) const = 0;
    virtual void saveResult(G& g, Type* ret, uint32_t at) const = 0;
    virtual void restoreResult(G& g, Type* ret, uint32_t at) const = 0;
    virtual void enterTry(G& g, uint32_t frame, int32_t body) const = 0;

    virtual void thunk(Compiler& c, bool hiddenRet, uint32_t addr, Method* m) const = 0;
};

const Target& wiiuTarget();
const Target& switch2Target();

}
