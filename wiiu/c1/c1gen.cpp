#include "c1impl.h"

namespace c1
{

void put(G& g, uint32_t word)
{
    g.words.push(word);
}

int32_t newLabel(G& g)
{
    g.labelPos.push(-1);
    return (int32_t)g.labelPos.count - 1;
}

void placeLabel(G& g, int32_t label)
{
    g.labelPos[(uint32_t)label] = (int32_t)g.words.count;
}

void branch(G& g, int32_t label)
{
    g.labelFixes.push(LabelFix{g.words.count, label, false});
    put(g, 0x48000000u);
}

static void condBits(Cond c, uint32_t* bo, uint32_t* bi)
{
    switch (c)
    {
        case cEq: case cFEq: *bo = 12; *bi = 2; return;
        case cNe: case cFNotEq: *bo = 4; *bi = 2; return;
        case cLt: case cLtU: case cFLt: *bo = 12; *bi = 0; return;
        case cGe: case cGeU: case cFNotLt: *bo = 4; *bi = 0; return;
        case cGt: case cGtU: case cFGt: *bo = 12; *bi = 1; return;
        case cLe: case cLeU: case cFNotGt: *bo = 4; *bi = 1; return;
        case cFUn: *bo = 12; *bi = 3; return;
        case cFNotUn: *bo = 4; *bi = 3; return;
    }
    *bo = 20;
    *bi = 0;
}

static void bcSkip(G& g, Cond c, bool invert, uint32_t skipWords)
{
    uint32_t bo, bi;
    condBits(c, &bo, &bi);
    if (invert)
        bo = bo == 12 ? 4 : 12;
    put(g, (16u << 26) | (bo << 21) | (bi << 16) | ((skipWords * 4 + 4) & 0xFFFC));
}

void branchIf(G& g, Cond cond, int32_t label)
{
    bcSkip(g, cond, true, 1);
    branch(g, label);
}

void callAbs(G& g, uint32_t addr)
{
    g.fixes.push(Fix{g.words.count * 4, fxRel24, addr, 0});
    put(g, 0x48000001u);
}

void callMethod(G& g, Method* m)
{
    bool viaC1 = false;
    uint32_t addr = methodCallAddr(*g.c, m, &viaC1);
    if (viaC1)
    {
        g.fixes.push(Fix{g.words.count * 4, fxRel24, 0, m});
        put(g, 0x48000001u);
        return;
    }
    callAbs(g, addr);
}

static uint32_t ha(uint32_t v)
{
    return ((v >> 16) + ((v & 0x8000) ? 1 : 0)) & 0xFFFF;
}

void loadAddr(G& g, uint32_t reg, uint32_t addr)
{
    g.fixes.push(Fix{g.words.count * 4, fxHa, addr, 0});
    put(g, iD(opAddis, reg, 0, (int32_t)ha(addr)));
    g.fixes.push(Fix{g.words.count * 4, fxLo, addr, 0});
    put(g, iD(opAddi, reg, reg, (int32_t)(addr & 0xFFFF)));
}

void loadAddrOf(G& g, uint32_t reg, Method* m)
{
    bool viaC1 = false;
    uint32_t addr = methodCallAddr(*g.c, m, &viaC1);
    if (!viaC1)
    {
        loadAddr(g, reg, addr);
        return;
    }
    g.fixes.push(Fix{g.words.count * 4, fxHa, 0, m});
    put(g, iD(opAddis, reg, 0, 0));
    g.fixes.push(Fix{g.words.count * 4, fxLo, 0, m});
    put(g, iD(opAddi, reg, reg, 0));
}

void li32(G& g, uint32_t reg, int32_t value)
{
    if (value >= -32768 && value <= 32767)
    {
        put(g, iD(opAddi, reg, 0, value));
        return;
    }
    put(g, iD(opAddis, reg, 0, (int32_t)((uint32_t)value >> 16)));
    if (value & 0xFFFF)
        put(g, iD(opOri, reg, reg, (int32_t)((uint32_t)value & 0xFFFF)));
}

static void checkOff(int32_t off)
{
    if (off < -32768 || off > 32767)
        fail("stack frame too large to address");
}

void lwz(G& g, uint32_t rt, int32_t off, uint32_t ra)
{
    checkOff(off);
    put(g, iD(opLwz, rt, ra, off));
}

void stw(G& g, uint32_t rs, int32_t off, uint32_t ra)
{
    checkOff(off);
    put(g, iD(opStw, rs, ra, off));
}

void addi(G& g, uint32_t rt, uint32_t ra, int32_t v)
{
    checkOff(v);
    put(g, iD(opAddi, rt, ra, v));
}

void mr(G& g, uint32_t ra, uint32_t rs)
{
    if (ra != rs)
        put(g, iX(rs, ra, rs, 444));
}

void copyMem(G& g, uint32_t dstReg, int32_t dstOff, uint32_t srcReg, int32_t srcOff, uint32_t size)
{
    if (size > 128)
    {
        if (dstReg != 3)
        {
            addi(g, 0, dstReg, dstOff);
            addi(g, 4, srcReg, srcOff);
            mr(g, 3, 0);
        }
        else
        {
            addi(g, 4, srcReg, srcOff);
            addi(g, 3, dstReg, dstOff);
        }
        li32(g, 5, (int32_t)size);
        callAbs(g, g.c->rt.memCopy);
        return;
    }
    uint32_t at = 0;
    while (at + 4 <= size)
    {
        put(g, iD(opLwz, 0, srcReg, srcOff + (int32_t)at));
        put(g, iD(opStw, 0, dstReg, dstOff + (int32_t)at));
        at += 4;
    }
    if (at + 2 <= size)
    {
        put(g, iD(opLhz, 0, srcReg, srcOff + (int32_t)at));
        put(g, iD(opSth, 0, dstReg, dstOff + (int32_t)at));
        at += 2;
    }
    if (at < size)
    {
        put(g, iD(opLbz, 0, srcReg, srcOff + (int32_t)at));
        put(g, iD(opStb, 0, dstReg, dstOff + (int32_t)at));
    }
}

void zeroMem(G& g, uint32_t dstReg, int32_t dstOff, uint32_t size)
{
    if (size > 128)
    {
        addi(g, 3, dstReg, dstOff);
        li32(g, 4, (int32_t)size);
        callAbs(g, g.c->rt.memZero);
        return;
    }
    put(g, iD(opAddi, 0, 0, 0));
    uint32_t at = 0;
    while (at + 4 <= size)
    {
        put(g, iD(opStw, 0, dstReg, dstOff + (int32_t)at));
        at += 4;
    }
    if (at + 2 <= size)
    {
        put(g, iD(opSth, 0, dstReg, dstOff + (int32_t)at));
        at += 2;
    }
    if (at < size)
        put(g, iD(opStb, 0, dstReg, dstOff + (int32_t)at));
}

void throwIf(G& g, Cond cond, int32_t kind)
{
    bcSkip(g, cond, true, 2);
    put(g, iD(opAddi, 3, 0, kind));
    callAbs(g, g.c->rt.throwKind);
}

void nullCheck(G& g, uint32_t reg)
{
    put(g, iD(opCmpi, 0, reg, 0));
    throwIf(g, cEq, 0);
}

void cardMark(G& g, uint32_t addrReg)
{
    loadAddr(g, 12, g.c->rt.cardTable);
    put(g, iD(opLwz, 12, 12, 0));
    put(g, iRlwinm(0, addrReg, 32 - 9, 9, 31));
    put(g, iX(12, 12, 0, 266));
    put(g, iD(opAddi, 0, 0, 1));
    put(g, iD(opStb, 0, 12, 0));
}

void gcPoll(G& g)
{
    loadAddr(g, 12, g.c->rt.gcFlag);
    put(g, iD(opLwz, 12, 12, 0));
    put(g, iD(opCmpi, 0, 12, 0));
    bcSkip(g, cEq, false, 1);
    callAbs(g, g.c->rt.gcPoll);
}

uint32_t temp(G& g, uint32_t size)
{
    g.tempUsed = (g.tempUsed + 7) & ~7u;
    uint32_t at = g.tempBase + g.tempUsed;
    g.tempUsed += size;
    if (g.tempUsed > g.tempMax)
        g.tempMax = g.tempUsed;
    return at;
}

SType stOf(Type* t)
{
    switch (t->kind)
    {
        case kPrim:
            switch (t->prim)
            {
                case pI8: case pU8: return SType{skI8, t};
                case pR4: return SType{skR4, t};
                case pR8: return SType{skR8, t};
                case pVoid: fail("void value on the IL stack");
                default: return SType{skI4, t};
            }
        case kValue: return SType{skVal, t};
        case kByRef: return SType{skPtr, t};
        case kVar: case kMVar: fail("open generic type in compiled code:", t->key);
        default: return SType{skRef, t};
    }
}

uint32_t stSize(const SType& s)
{
    switch (s.k)
    {
        case skI8: case skR8: return 8;
        case skVal: return (valueSize(s.t) + 7) & ~7u;
        default: return 4;
    }
}

uint32_t slotAt(G& g, uint32_t depth)
{
    if (depth >= 256)
        fail("IL stack too deep in", g.m->key);
    return g.slotOff[depth];
}

void push(G& g, SType s)
{
    uint32_t d = g.stack.count;
    if (d >= 256)
        fail("IL stack too deep in", g.m->key);
    uint32_t size = stSize(s);
    if (size > g.slotSize[d])
        g.slotSize[d] = size;
    if (d + 1 > g.maxDepth)
        g.maxDepth = d + 1;
    g.stack.push(s);
}

SType pop(G& g)
{
    if (!g.stack.count)
        fail("IL stack underflow in", g.m->key);
    return g.stack.pop();
}

SType topAt(G& g, uint32_t fromTop)
{
    if (fromTop >= g.stack.count)
        fail("IL stack underflow in", g.m->key);
    return g.stack[g.stack.count - 1 - fromTop];
}

void loadValue(G& g, const SType& s, uint32_t off, uint32_t baseReg, uint32_t r0, uint32_t r1Reg, uint32_t f)
{
    switch (s.k)
    {
        case skI8:
            put(g, iD(opLwz, r0, baseReg, (int32_t)off));
            put(g, iD(opLwz, r1Reg, baseReg, (int32_t)off + 4));
            return;
        case skR4: put(g, iD(opLfs, f, baseReg, (int32_t)off)); return;
        case skR8: put(g, iD(opLfd, f, baseReg, (int32_t)off)); return;
        case skVal: fail("value type loaded into registers");
        default: put(g, iD(opLwz, r0, baseReg, (int32_t)off)); return;
    }
}

void storeValue(G& g, const SType& s, uint32_t off, uint32_t baseReg, uint32_t r0, uint32_t r1Reg, uint32_t f)
{
    switch (s.k)
    {
        case skI8:
            put(g, iD(opStw, r0, baseReg, (int32_t)off));
            put(g, iD(opStw, r1Reg, baseReg, (int32_t)off + 4));
            return;
        case skR4: put(g, iD(opStfs, f, baseReg, (int32_t)off)); return;
        case skR8: put(g, iD(opStfd, f, baseReg, (int32_t)off)); return;
        case skVal: fail("value type stored from registers");
        default: put(g, iD(opStw, r0, baseReg, (int32_t)off)); return;
    }
}

void narrowReg(G& g, Type* t, uint32_t reg)
{
    if (t->kind != kPrim)
        return;
    switch (t->prim)
    {
        case pBool: case pU1: put(g, iD(opAndi, reg, reg, 0xFF)); return;
        case pI1: put(g, iX(reg, reg, 0, 954)); return;
        case pChar: case pU2: put(g, iD(opAndi, reg, reg, 0xFFFF)); return;
        case pI2: put(g, iX(reg, reg, 0, 922)); return;
        default: return;
    }
}

void loadTyped(G& g, Type* t, uint32_t baseReg, int32_t off, uint32_t dstDepth)
{
    uint32_t dst = slotAt(g, dstDepth);
    if (t->kind == kValue)
    {
        copyMem(g, 1, (int32_t)dst, baseReg, off, valueSize(t));
        return;
    }
    if (t->kind == kPrim)
    {
        switch (t->prim)
        {
            case pBool: case pU1: put(g, iD(opLbz, 3, baseReg, off)); break;
            case pI1: put(g, iD(opLbz, 3, baseReg, off)); put(g, iX(3, 3, 0, 954)); break;
            case pChar: case pU2: put(g, iD(opLhz, 3, baseReg, off)); break;
            case pI2: put(g, iD(opLha, 3, baseReg, off)); break;
            case pI8: case pU8:
                put(g, iD(opLwz, 3, baseReg, off));
                put(g, iD(opLwz, 4, baseReg, off + 4));
                stw(g, 3, (int32_t)dst);
                stw(g, 4, (int32_t)dst + 4);
                return;
            case pR4: put(g, iD(opLfs, 1, baseReg, off)); put(g, iD(opStfs, 1, 1, (int32_t)dst)); return;
            case pR8: put(g, iD(opLfd, 1, baseReg, off)); put(g, iD(opStfd, 1, 1, (int32_t)dst)); return;
            default: put(g, iD(opLwz, 3, baseReg, off)); break;
        }
        stw(g, 3, (int32_t)dst);
        return;
    }
    put(g, iD(opLwz, 3, baseReg, off));
    stw(g, 3, (int32_t)dst);
}

void storeTyped(G& g, Type* t, uint32_t baseReg, int32_t off, uint32_t srcDepth, bool barrier)
{
    uint32_t src = slotAt(g, srcDepth);
    if (t->kind == kValue)
    {
        uint32_t size = valueSize(t);
        copyMem(g, baseReg, off, 1, (int32_t)src, size);
        if (barrier && containsRefs(t))
        {
            addi(g, 3, baseReg, off);
            li32(g, 4, (int32_t)size);
            callAbs(g, g.c->rt.wbRange);
        }
        return;
    }
    if (t->kind == kPrim)
    {
        switch (t->prim)
        {
            case pBool: case pI1: case pU1: lwz(g, 3, (int32_t)src); put(g, iD(opStb, 3, baseReg, off)); return;
            case pChar: case pI2: case pU2: lwz(g, 3, (int32_t)src); put(g, iD(opSth, 3, baseReg, off)); return;
            case pI8: case pU8:
                lwz(g, 3, (int32_t)src);
                lwz(g, 4, (int32_t)src + 4);
                put(g, iD(opStw, 3, baseReg, off));
                put(g, iD(opStw, 4, baseReg, off + 4));
                return;
            case pR4:
                if (g.stack.count > srcDepth && g.stack[srcDepth].k == skR8)
                {
                    put(g, iD(opLfd, 1, 1, (int32_t)src));
                    put(g, iF(63, 1, 0, 1, 0, 12));
                }
                else
                    put(g, iD(opLfs, 1, 1, (int32_t)src));
                put(g, iD(opStfs, 1, baseReg, off));
                return;
            case pR8:
                if (g.stack.count > srcDepth && g.stack[srcDepth].k == skR4)
                    put(g, iD(opLfs, 1, 1, (int32_t)src));
                else
                    put(g, iD(opLfd, 1, 1, (int32_t)src));
                put(g, iD(opStfd, 1, baseReg, off));
                return;
            default: lwz(g, 3, (int32_t)src); put(g, iD(opStw, 3, baseReg, off)); return;
        }
    }
    lwz(g, 3, (int32_t)src);
    put(g, iD(opStw, 3, baseReg, off));
    if (barrier && isRef(t))
    {
        addi(g, 11, baseReg, off);
        cardMark(g, 11);
    }
}

static uint32_t readU8(G& g, uint32_t at) { return g.body.il[at]; }
static uint32_t readU16(G& g, uint32_t at) { return le16(g.body.il + at); }
static uint32_t readU32(G& g, uint32_t at) { return le32(g.body.il + at); }

static uint32_t operandSize(uint32_t op, const uint8_t* il, uint32_t at)
{
    if (op < 0x100)
    {
        switch (op)
        {
            case 0x0E: case 0x0F: case 0x10: case 0x11: case 0x12: case 0x13: case 0x1F:
            case 0x2B: case 0x2C: case 0x2D: case 0x2E: case 0x2F: case 0x30: case 0x31: case 0x32:
            case 0x33: case 0x34: case 0x35: case 0x36: case 0x37: case 0xDE:
                return 1;
            case 0x20: case 0x22: case 0x27: case 0x28: case 0x29: case 0x38: case 0x39: case 0x3A: case 0x3B:
            case 0x3C: case 0x3D: case 0x3E: case 0x3F: case 0x40: case 0x41: case 0x42: case 0x43: case 0x44:
            case 0x6F: case 0x70: case 0x71: case 0x72: case 0x73: case 0x74: case 0x75: case 0x79: case 0x7B:
            case 0x7C: case 0x7D: case 0x7E: case 0x7F: case 0x80: case 0x81: case 0x8C: case 0x8D: case 0x8F:
            case 0xA3: case 0xA4: case 0xA5: case 0xC2: case 0xC6: case 0xD0: case 0xDD:
                return 4;
            case 0x21: case 0x23:
                return 8;
            case 0x45:
                return 4 + 4 * le32(il + at);
            default:
                return 0;
        }
    }
    switch (op & 0xFF)
    {
        case 0x06: case 0x07: case 0x15: case 0x16: case 0x1C: case 0x1D: return 4;
        case 0x09: case 0x0A: case 0x0B: case 0x0C: case 0x0D: case 0x0E: return 2;
        case 0x12: case 0x19: return 1;
        default: return 0;
    }
}

static uint32_t smallSize(Type* t)
{
    if (t->kind != kPrim)
        return 0;
    switch (t->prim)
    {
        case pBool: case pI1: case pU1: return 1;
        case pChar: case pI2: case pU2: return 2;
        default: return 0;
    }
}

static void storeSmall(G& g, Type* t, uint32_t reg, uint32_t baseReg, int32_t off)
{
    uint32_t n = smallSize(t);
    put(g, iD(n == 1 ? opStb : n == 2 ? opSth : opStw, reg, baseReg, off));
}

static void spillArgsSafe(G& g)
{
    uint32_t save = temp(g, 8 * 4 + 8 * 8);
    for (uint32_t r = 3; r <= 10; ++r)
        stw(g, r, (int32_t)(save + (r - 3) * 4));
    for (uint32_t f = 1; f <= 8; ++f)
        put(g, iD(opStfd, f, 1, (int32_t)(save + 32 + (f - 1) * 8)));
    uint32_t gr = 3, fr = 1, stackAt = 8;
    if (g.hiddenRet)
    {
        lwz(g, 0, (int32_t)save);
        stw(g, 0, (int32_t)g.retPtrSlot);
        gr = 4;
    }
    for (uint32_t i = 0; i < g.argCount; ++i)
    {
        Type* t = g.argTypes[i];
        SType s = stOf(t);
        uint32_t home = g.argOff[i];
        switch (s.k)
        {
            case skI8:
                if ((gr - 3) & 1)
                    ++gr;
                if (gr <= 9)
                {
                    lwz(g, 3, (int32_t)(save + (gr - 3) * 4));
                    lwz(g, 4, (int32_t)(save + (gr - 2) * 4));
                    gr += 2;
                }
                else
                {
                    gr = 11;
                    stackAt = (stackAt + 7) & ~7u;
                    lwz(g, 3, (int32_t)(g.frameSize + stackAt));
                    lwz(g, 4, (int32_t)(g.frameSize + stackAt + 4));
                    stackAt += 8;
                }
                stw(g, 3, (int32_t)home);
                stw(g, 4, (int32_t)home + 4);
                break;
            case skR4:
            case skR8:
                if (fr <= 8)
                {
                    put(g, iD(opLfd, 1, 1, (int32_t)(save + 32 + (fr - 1) * 8)));
                    ++fr;
                }
                else
                {
                    if (s.k == skR8)
                        stackAt = (stackAt + 7) & ~7u;
                    put(g, iD(s.k == skR4 ? opLfs : opLfd, 1, 1, (int32_t)(g.frameSize + stackAt)));
                    stackAt += s.k == skR4 ? 4 : 8;
                }
                put(g, iD(s.k == skR4 ? opStfs : opStfd, 1, 1, (int32_t)home));
                break;
            case skVal:
                if (gr <= 10)
                    lwz(g, 11, (int32_t)(save + (gr++ - 3) * 4));
                else
                {
                    lwz(g, 11, (int32_t)(g.frameSize + stackAt));
                    stackAt += 4;
                }
                copyMem(g, 1, (int32_t)home, 11, 0, valueSize(t));
                break;
            default:
                if (gr <= 10)
                    lwz(g, 0, (int32_t)(save + (gr++ - 3) * 4));
                else
                {
                    lwz(g, 0, (int32_t)(g.frameSize + stackAt));
                    stackAt += 4;
                }
                storeSmall(g, t, 0, 1, (int32_t)home);
                break;
        }
    }
}

static void prologue(G& g)
{
    put(g, iD(opStwu, 1, 1, -(int32_t)g.frameSize));
    put(g, 0x7C0802A6u);
    stw(g, 0, (int32_t)g.frameSize + 4);
    if (g.hasEh)
    {
        for (uint32_t f = 14; f <= 31; ++f)
            put(g, iD(opStfd, f, 1, (int32_t)(g.nvBase + (f - 14) * 8)));
        put(g, iD(opStmw, 14, 1, (int32_t)(g.nvBase + 144)));
        put(g, iX(0, 0, 0, 19));
        stw(g, 0, (int32_t)(g.nvBase + 216));
    }
    g.tempUsed = 0;
    spillArgsSafe(g);
    for (uint32_t i = 0; i < g.localCount; ++i)
    {
        uint32_t size = valueSize(g.localTypes[i]);
        if (g.localTypes[i]->kind == kPrim && (g.localTypes[i]->prim == pI8 || g.localTypes[i]->prim == pU8 || g.localTypes[i]->prim == pR8))
            size = 8;
        else if (g.localTypes[i]->kind != kValue)
            size = size < 4 ? 4 : size;
        zeroMem(g, 1, (int32_t)g.localOff[i], (size + 3) & ~3u);
    }
}

static void epilogue(G& g)
{
    placeLabel(g, g.epilogue);
    if (g.hasEh)
    {
        lwz(g, 0, (int32_t)(g.nvBase + 216));
        put(g, (31u << 26) | (0u << 21) | (0xFFu << 12) | (144u << 1));
        put(g, iD(opLmw, 14, 1, (int32_t)(g.nvBase + 144)));
        for (uint32_t f = 14; f <= 31; ++f)
            put(g, iD(opLfd, f, 1, (int32_t)(g.nvBase + (f - 14) * 8)));
    }
    lwz(g, 0, (int32_t)g.frameSize + 4);
    put(g, 0x7C0803A6u);
    addi(g, 1, 1, (int32_t)g.frameSize);
    put(g, 0x4E800020u);
}

static Type* localType(G& g, uint32_t i)
{
    if (i >= g.localCount)
        fail("local index out of range in", g.m->key);
    return g.localTypes[i];
}

static Type* homeType(Type* t)
{
    return t;
}

static void loadHome(G& g, Type* t, uint32_t off)
{
    SType s = stOf(t);
    uint32_t d = g.stack.count;
    if (smallSize(t))
    {
        push(g, s);
        loadTyped(g, t, 1, (int32_t)off, d);
        return;
    }
    push(g, s);
    uint32_t dst = slotAt(g, d);
    if (s.k == skVal)
    {
        copyMem(g, 1, (int32_t)dst, 1, (int32_t)off, valueSize(t));
        return;
    }
    loadValue(g, s, off, 1, 3, 4, 1);
    storeValue(g, s, dst, 1, 3, 4, 1);
}

static void storeHome(G& g, Type* t, uint32_t off)
{
    SType v = pop(g);
    uint32_t src = slotAt(g, g.stack.count);
    SType s = stOf(t);
    if (s.k == skVal)
    {
        copyMem(g, 1, (int32_t)off, 1, (int32_t)src, valueSize(t));
        return;
    }
    if (s.k == skR4 || s.k == skR8)
    {
        if (v.k == skR4)
            put(g, iD(opLfs, 1, 1, (int32_t)src));
        else if (v.k == skR8)
            put(g, iD(opLfd, 1, 1, (int32_t)src));
        else
            fail("float store of a non-float value in", g.m->key);
        if (s.k == skR4 && v.k == skR8)
            put(g, iF(63, 1, 0, 1, 0, 12));
        put(g, iD(s.k == skR4 ? opStfs : opStfd, 1, 1, (int32_t)off));
        return;
    }
    if (s.k == skI8)
    {
        lwz(g, 3, (int32_t)src);
        lwz(g, 4, (int32_t)src + 4);
        stw(g, 3, (int32_t)off);
        stw(g, 4, (int32_t)off + 4);
        return;
    }
    if (v.k == skI8)
        lwz(g, 3, (int32_t)src + 4);
    else
        lwz(g, 3, (int32_t)src);
    storeSmall(g, t, 3, 1, (int32_t)off);
}

static SType binaryResult(SType a, SType b)
{
    if (a.k == skR8 || b.k == skR8)
        return SType{skR8, primType(pR8)};
    if (a.k == skR4 || b.k == skR4)
        return SType{skR4, primType(pR4)};
    if (a.k == skI8 || b.k == skI8)
        return SType{skI8, primType(pI8)};
    if (a.k == skPtr || b.k == skPtr)
        return SType{skPtr, a.k == skPtr ? a.t : b.t};
    return SType{skI4, primType(pI4)};
}

static void loadF(G& g, const SType& s, uint32_t off, uint32_t f)
{
    if (s.k == skR4)
        put(g, iD(opLfs, f, 1, (int32_t)off));
    else if (s.k == skR8)
        put(g, iD(opLfd, f, 1, (int32_t)off));
    else
        fail("float operation on a non-float value in", g.m->key);
}

static void load64(G& g, const SType& s, uint32_t off, uint32_t hi, uint32_t lo)
{
    if (s.k == skI8)
    {
        lwz(g, hi, (int32_t)off);
        lwz(g, lo, (int32_t)off + 4);
        return;
    }
    lwz(g, lo, (int32_t)off);
    put(g, iX(lo, hi, 0, 824) | (31u << 11));
}

static void arith(G& g, uint32_t op)
{
    SType b = pop(g);
    SType a = pop(g);
    uint32_t da = g.stack.count;
    SType r = binaryResult(a, b);
    if ((op == 0x62 || op == 0x63 || op == 0x64))
        r = a.k == skI8 ? SType{skI8, primType(pI8)} : a.k == skPtr ? a : SType{skI4, primType(pI4)};
    push(g, r);
    uint32_t sa = slotAt(g, da), sb = slotAt(g, da + 1);
    if (r.k == skR4 || r.k == skR8)
    {
        loadF(g, a, sa, 1);
        loadF(g, b, sb, 2);
        bool single = r.k == skR4;
        uint32_t fop = single ? 59 : 63;
        switch (op)
        {
            case 0x58: put(g, iF(fop, 1, 1, 2, 0, 21)); break;
            case 0x59: put(g, iF(fop, 1, 1, 2, 0, 20)); break;
            case 0x5A: put(g, iF(fop, 1, 1, 0, 2, 25)); break;
            case 0x5B: put(g, iF(fop, 1, 1, 2, 0, 18)); break;
            case 0x5D:
                callAbs(g, single ? g.c->rt.fmodf : g.c->rt.fmod);
                break;
            default: failf("unsupported float operator", op);
        }
        put(g, iD(single ? opStfs : opStfd, 1, 1, (int32_t)sa));
        return;
    }
    if (r.k == skI8)
    {
        if (op == 0x62 || op == 0x63 || op == 0x64)
        {
            load64(g, a, sa, 3, 4);
            lwz(g, 5, (int32_t)sb + (b.k == skI8 ? 4 : 0));
            callAbs(g, op == 0x62 ? g.c->rt.shlI8 : op == 0x63 ? g.c->rt.shrI8 : g.c->rt.shrU8);
            stw(g, 3, (int32_t)sa);
            stw(g, 4, (int32_t)sa + 4);
            return;
        }
        load64(g, a, sa, 3, 4);
        load64(g, b, sb, 5, 6);
        switch (op)
        {
            case 0x58: put(g, iX(4, 4, 6, 10)); put(g, iX(3, 3, 5, 138)); break;
            case 0x59: put(g, iX(4, 6, 4, 8)); put(g, iX(3, 5, 3, 136)); break;
            case 0x5A: callAbs(g, g.c->rt.mulI8); break;
            case 0x5B: callAbs(g, g.c->rt.divI8); break;
            case 0x5C: callAbs(g, g.c->rt.divU8); break;
            case 0x5D: callAbs(g, g.c->rt.remI8); break;
            case 0x5E: callAbs(g, g.c->rt.remU8); break;
            case 0x5F: put(g, iX(3, 3, 5, 28)); put(g, iX(4, 4, 6, 28)); break;
            case 0x60: put(g, iX(3, 3, 5, 444)); put(g, iX(4, 4, 6, 444)); break;
            case 0x61: put(g, iX(3, 3, 5, 316)); put(g, iX(4, 4, 6, 316)); break;
            default: failf("unsupported long operator", op);
        }
        stw(g, 3, (int32_t)sa);
        stw(g, 4, (int32_t)sa + 4);
        return;
    }
    lwz(g, 3, (int32_t)sa + (a.k == skI8 ? 4 : 0));
    lwz(g, 4, (int32_t)sb + (b.k == skI8 ? 4 : 0));
    switch (op)
    {
        case 0x58: put(g, iX(3, 3, 4, 266)); break;
        case 0x59: put(g, iX(3, 4, 3, 40)); break;
        case 0x5A: put(g, iX(3, 3, 4, 235)); break;
        case 0x5B: callAbs(g, g.c->rt.divI4); break;
        case 0x5C: callAbs(g, g.c->rt.divU4); break;
        case 0x5D: callAbs(g, g.c->rt.remI4); break;
        case 0x5E: callAbs(g, g.c->rt.remU4); break;
        case 0x5F: put(g, iX(3, 3, 4, 28)); break;
        case 0x60: put(g, iX(3, 3, 4, 444)); break;
        case 0x61: put(g, iX(3, 3, 4, 316)); break;
        case 0x62: put(g, iD(opAndi, 4, 4, 31)); put(g, iX(3, 3, 4, 24)); break;
        case 0x63: put(g, iD(opAndi, 4, 4, 31)); put(g, iX(3, 3, 4, 792)); break;
        case 0x64: put(g, iD(opAndi, 4, 4, 31)); put(g, iX(3, 3, 4, 536)); break;
        default: failf("unsupported integer operator", op);
    }
    stw(g, 3, (int32_t)sa);
}

static void ovfArith(G& g, uint32_t op)
{
    SType b = pop(g);
    SType a = pop(g);
    uint32_t da = g.stack.count;
    SType r = binaryResult(a, b);
    push(g, r);
    uint32_t sa = slotAt(g, da), sb = slotAt(g, da + 1);
    if (r.k == skI8)
    {
        const Runtime& rt = g.c->rt;
        uint32_t helpers[] = {rt.addOvfI8, rt.addOvfU8, rt.mulOvfI8, rt.mulOvfU8, rt.subOvfI8, rt.subOvfU8};
        load64(g, a, sa, 3, 4);
        load64(g, b, sb, 5, 6);
        callAbs(g, helpers[op - 0xD6]);
        stw(g, 3, (int32_t)sa);
        stw(g, 4, (int32_t)sa + 4);
        return;
    }
    lwz(g, 3, (int32_t)sa);
    lwz(g, 4, (int32_t)sb);
    bool un = op == 0xD7 || op == 0xD9 || op == 0xDB;
    uint32_t base = op == 0xD6 || op == 0xD7 ? 0 : op == 0xD8 || op == 0xD9 ? 1 : 2;
    if (base == 0)
    {
        if (un)
        {
            put(g, iX(5, 3, 4, 10));
            put(g, iD(opAddi, 6, 0, 0));
            put(g, iX(6, 6, 0, 202));
            mr(g, 3, 5);
            put(g, iD(opCmpi, 0, 6, 0));
            throwIf(g, cNe, 4);
        }
        else
        {
            put(g, iX(5, 3, 4, 266));
            put(g, iX(3, 6, 5, 316));
            put(g, iX(4, 7, 5, 316));
            put(g, iX(6, 6, 7, 28));
            mr(g, 3, 5);
            put(g, iD(opCmpi, 0, 6, 0));
            throwIf(g, cLt, 4);
        }
    }
    else if (base == 1)
    {
        if (un)
        {
            put(g, iX(0, 3, 4, 32));
            throwIf(g, cLtU, 4);
            put(g, iX(3, 4, 3, 40));
        }
        else
        {
            put(g, iX(5, 4, 3, 40));
            put(g, iX(3, 6, 4, 316));
            put(g, iX(3, 7, 5, 316));
            put(g, iX(6, 6, 7, 28));
            mr(g, 3, 5);
            put(g, iD(opCmpi, 0, 6, 0));
            throwIf(g, cLt, 4);
        }
    }
    else
    {
        if (un)
        {
            put(g, iX(5, 3, 4, 11));
            put(g, iX(3, 3, 4, 235));
            put(g, iD(opCmpi, 0, 5, 0));
            throwIf(g, cNe, 4);
        }
        else
        {
            put(g, iX(5, 3, 4, 75));
            put(g, iX(3, 3, 4, 235));
            put(g, iX(3, 6, 0, 824) | (31u << 11));
            put(g, iX(0, 5, 6, 0));
            throwIf(g, cNe, 4);
        }
    }
    stw(g, 3, (int32_t)sa);
}

static void unaryOp(G& g, uint32_t op)
{
    SType a = topAt(g, 0);
    uint32_t sa = slotAt(g, g.stack.count - 1);
    if (a.k == skR4 || a.k == skR8)
    {
        if (op != 0x65)
            fail("not on a float in", g.m->key);
        loadF(g, a, sa, 1);
        put(g, iF(63, 1, 0, 1, 0, 40));
        put(g, iD(a.k == skR4 ? opStfs : opStfd, 1, 1, (int32_t)sa));
        return;
    }
    if (a.k == skI8)
    {
        lwz(g, 3, (int32_t)sa);
        lwz(g, 4, (int32_t)sa + 4);
        if (op == 0x65)
        {
            put(g, iD(opSubfic, 4, 4, 0));
            put(g, iX(3, 3, 0, 200));
        }
        else
        {
            put(g, iX(3, 3, 3, 124));
            put(g, iX(4, 4, 4, 124));
        }
        stw(g, 3, (int32_t)sa);
        stw(g, 4, (int32_t)sa + 4);
        return;
    }
    lwz(g, 3, (int32_t)sa);
    if (op == 0x65)
        put(g, iX(3, 3, 0, 104));
    else
        put(g, iX(3, 3, 3, 124));
    stw(g, 3, (int32_t)sa);
}

static void intToDouble(G& g, uint32_t reg, bool unsignedValue, uint32_t f)
{
    uint32_t t = temp(g, 8);
    put(g, iD(opAddis, 0, 0, 0x4330));
    stw(g, 0, (int32_t)t);
    if (!unsignedValue)
        put(g, iD(opXoris, reg, reg, 0x8000));
    stw(g, reg, (int32_t)t + 4);
    put(g, iD(opLfd, f, 1, (int32_t)t));
    uint32_t magic = g.c->doubleConst(unsignedValue ? 0x4330000000000000ull : 0x4330000080000000ull);
    loadAddr(g, 12, magic);
    put(g, iD(opLfd, 13, 12, 0));
    put(g, iF(63, f, f, 13, 0, 20));
}

static void convert(G& g, uint32_t op)
{
    SType a = pop(g);
    uint32_t d = g.stack.count;
    uint32_t s = slotAt(g, d);
    bool fromF = a.k == skR4 || a.k == skR8;
    bool from8 = a.k == skI8;
    Prim to;
    bool checked = false, srcUnsigned = false;
    switch (op)
    {
        case 0x67: to = pI1; break;
        case 0x68: to = pI2; break;
        case 0x69: to = pI4; break;
        case 0x6A: to = pI8; break;
        case 0x6B: to = pR4; break;
        case 0x6C: to = pR8; break;
        case 0x6D: to = pU4; break;
        case 0x6E: to = pU8; break;
        case 0x76: to = pR8; srcUnsigned = true; break;
        case 0xD1: to = pU2; break;
        case 0xD2: to = pU1; break;
        case 0xD3: to = pI; break;
        case 0xE0: to = pU; break;
        case 0xB3: to = pI1; checked = true; break;
        case 0xB4: to = pU1; checked = true; break;
        case 0xB5: to = pI2; checked = true; break;
        case 0xB6: to = pU2; checked = true; break;
        case 0xB7: to = pI4; checked = true; break;
        case 0xB8: to = pU4; checked = true; break;
        case 0xB9: to = pI8; checked = true; break;
        case 0xBA: to = pU8; checked = true; break;
        case 0xD4: to = pI; checked = true; break;
        case 0xD5: to = pU; checked = true; break;
        case 0x82: to = pI1; checked = true; srcUnsigned = true; break;
        case 0x83: to = pI2; checked = true; srcUnsigned = true; break;
        case 0x84: to = pI4; checked = true; srcUnsigned = true; break;
        case 0x85: to = pI8; checked = true; srcUnsigned = true; break;
        case 0x86: to = pU1; checked = true; srcUnsigned = true; break;
        case 0x87: to = pU2; checked = true; srcUnsigned = true; break;
        case 0x88: to = pU4; checked = true; srcUnsigned = true; break;
        case 0x89: to = pU8; checked = true; srcUnsigned = true; break;
        case 0x8A: to = pI; checked = true; srcUnsigned = true; break;
        case 0x8B: to = pU; checked = true; srcUnsigned = true; break;
        default: failf("unsupported conversion", op);
    }
    if (to == pR4 || to == pR8)
    {
        SType r = SType{to == pR4 ? skR4 : skR8, primType(to)};
        push(g, r);
        if (fromF)
            loadF(g, a, s, 1);
        else if (from8)
        {
            lwz(g, 3, (int32_t)s);
            lwz(g, 4, (int32_t)s + 4);
            callAbs(g, srcUnsigned ? g.c->rt.u8ToR8 : g.c->rt.i8ToR8);
        }
        else
        {
            lwz(g, 3, (int32_t)s);
            intToDouble(g, 3, srcUnsigned, 1);
        }
        if (to == pR4)
            put(g, iF(63, 1, 0, 1, 0, 12));
        put(g, iD(to == pR4 ? opStfs : opStfd, 1, 1, (int32_t)s));
        return;
    }
    if (to == pI8 || to == pU8)
    {
        push(g, SType{skI8, primType(to)});
        if (fromF)
        {
            loadF(g, a, s, 1);
            if (checked)
                callAbs(g, to == pI8 ? g.c->rt.d2i8Ovf : g.c->rt.d2u8Ovf);
            else
                callAbs(g, to == pI8 ? g.c->rt.d2i8 : g.c->rt.d2u8);
        }
        else if (from8)
        {
            lwz(g, 3, (int32_t)s);
            lwz(g, 4, (int32_t)s + 4);
            if (checked && ((srcUnsigned && to == pI8) || (!srcUnsigned && to == pU8)))
            {
                put(g, iD(opCmpi, 0, 3, 0));
                throwIf(g, cLt, 4);
            }
        }
        else
        {
            lwz(g, 4, (int32_t)s);
            if (srcUnsigned || a.k == skPtr || (op == 0x6E) || to == pU8)
            {
                if (checked && !srcUnsigned && to == pU8)
                {
                    put(g, iD(opCmpi, 0, 4, 0));
                    throwIf(g, cLt, 4);
                }
                if (op == 0x6A && !srcUnsigned)
                    put(g, iX(4, 3, 0, 824) | (31u << 11));
                else
                    put(g, iD(opAddi, 3, 0, 0));
            }
            else
                put(g, iX(4, 3, 0, 824) | (31u << 11));
        }
        stw(g, 3, (int32_t)s);
        stw(g, 4, (int32_t)s + 4);
        return;
    }
    push(g, SType{skI4, primType(to == pI || to == pU ? pI4 : to)});
    if (fromF && checked)
    {
        loadF(g, a, s, 1);
        callAbs(g, g.c->rt.d2i8Ovf);
        stw(g, 3, (int32_t)s);
        stw(g, 4, (int32_t)s + 4);
        fromF = false;
        from8 = true;
        srcUnsigned = false;
    }
    if (fromF)
    {
        loadF(g, a, s, 1);
        bool uns = to == pU4 || to == pU || to == pU1 || to == pU2;
        callAbs(g, uns && (to == pU4 || to == pU) ? g.c->rt.d2u4 : g.c->rt.d2i4);
    }
    else if (from8)
    {
        if (checked)
        {
            lwz(g, 3, (int32_t)s);
            lwz(g, 4, (int32_t)s + 4);
            bool destSigned = to == pI4 || to == pI || to == pI1 || to == pI2;
            if (destSigned && !srcUnsigned)
            {
                put(g, iX(4, 5, 0, 824) | (31u << 11));
                put(g, iX(0, 3, 5, 0));
                throwIf(g, cNe, 4);
            }
            else
            {
                put(g, iD(opCmpi, 0, 3, 0));
                throwIf(g, cNe, 4);
                srcUnsigned = true;
            }
            mr(g, 3, 4);
        }
        else
            lwz(g, 3, (int32_t)s + 4);
    }
    else
        lwz(g, 3, (int32_t)s);
    if (checked && !fromF)
    {
        switch (to)
        {
            case pI1:
                if (srcUnsigned)
                {
                    put(g, iD(opCmpli, 0, 3, 0x7F));
                    throwIf(g, cGtU, 4);
                    break;
                }
                put(g, iX(3, 4, 0, 954));
                put(g, iX(0, 3, 4, 0));
                throwIf(g, cNe, 4);
                break;
            case pU1:
                put(g, iD(opCmpli, 0, 3, 0xFF));
                throwIf(g, cGtU, 4);
                break;
            case pI2:
                if (srcUnsigned)
                {
                    put(g, iD(opCmpli, 0, 3, 0x7FFF));
                    throwIf(g, cGtU, 4);
                    break;
                }
                put(g, iX(3, 4, 0, 922));
                put(g, iX(0, 3, 4, 0));
                throwIf(g, cNe, 4);
                break;
            case pU2:
                put(g, iD(opCmpli, 0, 3, 0xFFFF));
                throwIf(g, cGtU, 4);
                break;
            case pU4:
            case pU:
                if (!srcUnsigned)
                {
                    put(g, iD(opCmpi, 0, 3, 0));
                    throwIf(g, cLt, 4);
                }
                break;
            case pI4:
            case pI:
                if (srcUnsigned)
                {
                    put(g, iD(opCmpi, 0, 3, 0));
                    throwIf(g, cLt, 4);
                }
                break;
            default:
                break;
        }
    }
    narrowReg(g, primType(to), 3);
    stw(g, 3, (int32_t)s);
}

static Cond compareTop(G& g, uint32_t op, bool forBranch)
{
    SType b = pop(g);
    SType a = pop(g);
    uint32_t sa = slotAt(g, g.stack.count), sb = slotAt(g, g.stack.count + 1);
    uint32_t kind = op;
    bool un = false;
    Cond c = cEq;
    if (forBranch)
    {
        switch (op)
        {
            case 0x3B: c = cEq; break;
            case 0x3C: c = cGe; break;
            case 0x3D: c = cGt; break;
            case 0x3E: c = cLe; break;
            case 0x3F: c = cLt; break;
            case 0x40: c = cNe; un = true; break;
            case 0x41: c = cGe; un = true; break;
            case 0x42: c = cGt; un = true; break;
            case 0x43: c = cLe; un = true; break;
            case 0x44: c = cLt; un = true; break;
        }
    }
    else
    {
        switch (op)
        {
            case 0xFE01: c = cEq; break;
            case 0xFE02: c = cGt; break;
            case 0xFE03: c = cGt; un = true; break;
            case 0xFE04: c = cLt; break;
            case 0xFE05: c = cLt; un = true; break;
        }
    }
    (void)kind;
    if (a.k == skR4 || a.k == skR8 || b.k == skR4 || b.k == skR8)
    {
        loadF(g, a, sa, 1);
        loadF(g, b, sb, 2);
        put(g, (63u << 26) | (0u << 23) | (1u << 16) | (2u << 11));
        auto cror = [&](uint32_t bt, uint32_t ba, uint32_t bb) { put(g, (19u << 26) | (bt << 21) | (ba << 16) | (bb << 11) | (449u << 1)); };
        switch (c)
        {
            case cEq: return un ? cFEq : cFEq;
            case cNe: return cFNotEq;
            case cLt: if (un) { cror(0, 0, 3); } return cFLt;
            case cGt: if (un) { cror(1, 1, 3); } return cFGt;
            case cGe: if (un) return cFNotLt; cror(1, 1, 2); return cFGt;
            case cLe: if (un) return cFNotGt; cror(0, 0, 2); return cFLt;
            default: return cFEq;
        }
    }
    bool unsignedCompare = un || a.k == skRef || b.k == skRef || a.k == skPtr || b.k == skPtr;
    if (a.k == skI8 || b.k == skI8)
    {
        load64(g, a, sa, 3, 4);
        load64(g, b, sb, 5, 6);
        put(g, iX(0, 3, 5, unsignedCompare ? 32u : 0u));
        bcSkip(g, cNe, false, 1);
        put(g, iX(0, 4, 6, 32));
    }
    else
    {
        lwz(g, 3, (int32_t)sa);
        lwz(g, 4, (int32_t)sb);
        put(g, iX(0, 3, 4, unsignedCompare ? 32u : 0u));
    }
    return c;
}

static void boolFromCond(G& g, Cond c, uint32_t dst)
{
    put(g, iD(opAddi, 3, 0, 1));
    bcSkip(g, c, false, 1);
    put(g, iD(opAddi, 3, 0, 0));
    stw(g, 3, (int32_t)dst);
}

static TryRegion* regionForHandler(G& g, uint32_t offset, uint32_t* clauseOut)
{
    for (uint32_t i = 0; i < g.trys.count; ++i)
    {
        TryRegion& r = g.trys[i];
        for (uint32_t k = 0; k < r.clauseCount; ++k)
        {
            EhClause& cl = g.body.clauses[r.clauseFirst + k];
            if (offset >= cl.handlerStart && offset < cl.handlerEnd)
            {
                *clauseOut = r.clauseFirst + k;
                return &r;
            }
            if ((cl.flags & 1) && offset >= cl.filterStart && offset < cl.handlerStart)
            {
                *clauseOut = r.clauseFirst + k;
                return &r;
            }
        }
    }
    return 0;
}

static FinallyInfo* finallyOf(G& g, uint32_t clause)
{
    for (uint32_t i = 0; i < g.finallys.count; ++i)
        if (g.finallys[i].clause == clause)
            return &g.finallys[i];
    fail("finally bookkeeping lost in", g.m->key);
}

static void popTry(G& g, TryRegion& r)
{
    put(g, iRlwinm(11, 1, 0, 0, 11));
    lwz(g, 0, (int32_t)r.frame);
    stw(g, 0, (int32_t)g.c->rt.tryTop, 11);
}

static void pushTry(G& g, TryRegion& r)
{
    put(g, iRlwinm(11, 1, 0, 0, 11));
    addi(g, 12, 1, (int32_t)r.frame);
    lwz(g, 0, (int32_t)g.c->rt.tryTop, 11);
    stw(g, 0, 0, 12);
    stw(g, 12, (int32_t)g.c->rt.tryTop, 11);
    stw(g, 31, (int32_t)r.frame + 4);
    put(g, 0x48000005u);
    put(g, 0x7D8802A6u);
    uint32_t base = g.words.count - 1;
    int32_t body = newLabel(g);
    uint32_t addiAt = g.words.count;
    put(g, iD(opAddi, 12, 12, 0));
    stw(g, 12, (int32_t)r.frame + 8);
    lwz(g, 0, 0);
    stw(g, 0, (int32_t)r.frame + 12);
    stw(g, 1, (int32_t)r.frame + 16);
    branch(g, body);
    uint32_t recv = g.words.count;
    g.words[addiAt] = iD(opAddi, 12, 12, (int32_t)((recv - base) * 4));
    put(g, iRlwinm(11, 1, 0, 0, 11));
    lwz(g, 3, (int32_t)g.c->rt.curEx, 11);
    stw(g, 3, (int32_t)r.exSlot);
    for (uint32_t k = 0; k < r.clauseCount; ++k)
    {
        uint32_t ci = r.clauseFirst + k;
        EhClause& cl = g.body.clauses[ci];
        int32_t next = newLabel(g);
        if (cl.flags == 0)
        {
            Type* ct = typeFromToken(g.a, cl.classToken, &g.ctx);
            lwz(g, 3, (int32_t)r.exSlot);
            if (!ct->isObject)
            {
                loadAddr(g, 4, g.c->rtOf(ct));
                callAbs(g, g.c->rt.isInst);
                put(g, iD(opCmpi, 0, 3, 0));
                branchIf(g, cEq, next);
            }
            stw(g, 3, (int32_t)slotAt(g, 0));
            branch(g, g.ilLabel[cl.handlerStart]);
        }
        else if (cl.flags & 1)
        {
            lwz(g, 3, (int32_t)r.exSlot);
            stw(g, 3, (int32_t)slotAt(g, 0));
            g.states[cl.filterStart].known = true;
            branch(g, g.ilLabel[cl.filterStart]);
            cl.classToken = (uint32_t)next;
        }
        else
        {
            FinallyInfo* fi = finallyOf(g, ci);
            put(g, iD(opAddi, 0, 0, 0));
            stw(g, 0, (int32_t)fi->stateSlot);
            branch(g, g.ilLabel[cl.handlerStart]);
        }
        placeLabel(g, next);
    }
    lwz(g, 3, (int32_t)r.exSlot);
    callAbs(g, g.c->rt.throwObj);
    placeLabel(g, body);
}

static void emitLeave(G& g, uint32_t here, uint32_t target)
{
    g.stack.clear();
    for (uint32_t pass = 0; pass < g.trys.count; ++pass)
    {
        TryRegion* best = 0;
        for (uint32_t i = 0; i < g.trys.count; ++i)
        {
            TryRegion& r = g.trys[i];
            bool inside = here >= r.start && here < r.end;
            bool targetInside = target >= r.start && target < r.end;
            if (!inside || targetInside || r.recvLabel == -2)
                continue;
            if (!best || (r.end - r.start) < (best->end - best->start))
                best = &r;
        }
        if (!best)
            break;
        best->recvLabel = -2;
        popTry(g, *best);
        for (uint32_t k = 0; k < best->clauseCount; ++k)
        {
            uint32_t ci = best->clauseFirst + k;
            EhClause& cl = g.body.clauses[ci];
            if (!(cl.flags & 2))
                continue;
            FinallyInfo* fi = finallyOf(g, ci);
            uint32_t id = ++g.nextFinId;
            int32_t cont;
            if (g.emit)
            {
                uint32_t idx = 0;
                while (idx < fi->ids.count && fi->ids[idx] != id)
                    ++idx;
                if (idx == fi->ids.count)
                    fail("finally continuation lost in", g.m->key);
                cont = fi->labels[idx];
            }
            else
            {
                fi->ids.push(id);
                cont = newLabel(g);
                fi->labels.push(cont);
            }
            li32(g, 0, (int32_t)id);
            stw(g, 0, (int32_t)fi->stateSlot);
            branch(g, g.ilLabel[cl.handlerStart]);
            placeLabel(g, cont);
        }
    }
    for (uint32_t i = 0; i < g.trys.count; ++i)
        if (g.trys[i].recvLabel == -2)
            g.trys[i].recvLabel = -1;
    if (target <= here)
        gcPoll(g);
    branch(g, g.ilLabel[target]);
}

static void emitEndFinally(G& g, uint32_t here)
{
    uint32_t ci;
    TryRegion* r = regionForHandler(g, here, &ci);
    if (!r)
        fail("endfinally outside a finally in", g.m->key);
    FinallyInfo* fi = finallyOf(g, ci);
    lwz(g, 0, (int32_t)fi->stateSlot);
    for (uint32_t k = 0; k < fi->ids.count; ++k)
    {
        li32(g, 12, (int32_t)fi->ids[k]);
        put(g, iX(0, 0, 12, 0));
        branchIf(g, cEq, fi->labels[k]);
    }
    lwz(g, 3, (int32_t)r->exSlot);
    callAbs(g, g.c->rt.throwObj);
    g.stack.clear();
}

static void mergeState(G& g, uint32_t target)
{
    if (target >= g.body.ilSize)
        fail("branch out of the method in", g.m->key);
    State& s = g.states[target];
    if (!s.known)
    {
        s.known = true;
        s.depth = g.stack.count;
        s.items = scratchArray<SType>(s.depth + 1);
        for (uint32_t i = 0; i < s.depth; ++i)
            s.items[i] = g.stack[i];
        return;
    }
    if (s.depth != g.stack.count)
        fail("IL stack depth differs at a branch target in", g.m->key);
    for (uint32_t i = 0; i < s.depth; ++i)
    {
        SType& have = s.items[i];
        const SType& got = g.stack[i];
        if (have.k != got.k)
        {
            if ((have.k == skR4 && got.k == skR8) || (have.k == skR8 && got.k == skR4))
                fail("mixed float widths at a branch target in", g.m->key);
            if ((have.k == skRef || have.k == skPtr || have.k == skI4) && (got.k == skRef || got.k == skPtr || got.k == skI4))
                continue;
            fail("IL stack types differ at a branch target in", g.m->key);
        }
        if (have.k == skVal && have.t != got.t)
            fail("value types differ at a branch target in", g.m->key);
    }
}

static void condBranch(G& g, Cond c, uint32_t here, uint32_t target)
{
    mergeState(g, target);
    if (target <= here)
    {
        int32_t skip = newLabel(g);
        branchIf(g, (Cond)c, skip);
        int32_t over = newLabel(g);
        branch(g, over);
        placeLabel(g, skip);
        gcPoll(g);
        branch(g, g.ilLabel[target]);
        placeLabel(g, over);
        return;
    }
    branchIf(g, c, g.ilLabel[target]);
}

static void elemAddress(G& g, Type* elem, uint32_t arrDepth, uint32_t idxDepth)
{
    lwz(g, 11, (int32_t)slotAt(g, arrDepth));
    nullCheck(g, 11);
    SType is = g.stack.count > idxDepth ? g.stack[idxDepth] : SType{skI4, 0};
    lwz(g, 4, (int32_t)slotAt(g, idxDepth) + (is.k == skI8 ? 4 : 0));
    put(g, iD(opLwz, 0, 11, 4));
    put(g, iX(0, 4, 0, 32));
    throwIf(g, cGeU, 1);
    uint32_t es = valueSize(elem);
    if (es == 1)
        put(g, iX(11, 11, 4, 266));
    else if (es == 2 || es == 4 || es == 8)
    {
        put(g, iRlwinm(4, 4, es == 2 ? 1 : es == 4 ? 2 : 3, 0, es == 2 ? 30 : es == 4 ? 29 : 28));
        put(g, iX(11, 11, 4, 266));
    }
    else
    {
        li32(g, 0, (int32_t)es);
        put(g, iX(4, 4, 0, 235));
        put(g, iX(11, 11, 4, 266));
    }
    addi(g, 11, 11, 8);
}

static Type* elemFor(uint32_t op)
{
    switch (op)
    {
        case 0x90: case 0x9C: return primType(pI1);
        case 0x91: case 0xD2: return primType(pU1);
        case 0x92: case 0x9D: return primType(pI2);
        case 0x93: return primType(pU2);
        case 0x94: case 0x9E: return primType(pI4);
        case 0x95: return primType(pU4);
        case 0x96: case 0x9F: return primType(pI8);
        case 0x97: case 0x9B: return primType(pI);
        case 0x98: case 0xA0: return primType(pR4);
        case 0x99: case 0xA1: return primType(pR8);
        default: return 0;
    }
}

static Type* indType(uint32_t op)
{
    switch (op)
    {
        case 0x46: case 0x52: return primType(pI1);
        case 0x47: return primType(pU1);
        case 0x48: case 0x53: return primType(pI2);
        case 0x49: return primType(pU2);
        case 0x4A: case 0x54: return primType(pI4);
        case 0x4B: return primType(pU4);
        case 0x4C: case 0x55: return primType(pI8);
        case 0x4D: case 0xDF: return primType(pI);
        case 0x4E: case 0x56: return primType(pR4);
        case 0x4F: case 0x57: return primType(pR8);
        default: return 0;
    }
}

static void staticAccess(G& g, Field* f, int kind)
{
    Type* owner = f->owner;
    uint32_t state;
    Method* cctor;
    if (!(g.m->owner == owner && sameText(g.m->name, ".cctor")) && g.c->cctorOf(owner, &state, &cctor))
    {
        loadAddr(g, 11, state);
        put(g, iD(opLbz, 0, 11, 0));
        put(g, iD(opCmpi, 0, 0, 2));
        int32_t done = newLabel(g);
        branchIf(g, cEq, done);
        mr(g, 3, 11);
        loadAddrOf(g, 4, cctor);
        callAbs(g, g.c->rt.cctorRun);
        placeLabel(g, done);
    }
    if (f->isThreadStatic)
    {
        put(g, iRlwinm(11, 1, 0, 0, 11));
        g.c->staticAddr(f);
        if (f->threadRaw)
            addi(g, 11, 11, (int32_t)(g.c->rt.tlsRaw + f->threadIndex));
        else
            addi(g, 11, 11, (int32_t)(g.c->rt.tls + f->threadIndex * 4));
    }
    else
        loadAddr(g, 11, g.c->staticAddr(f));
    if (kind == 0)
    {
        uint32_t d = g.stack.count;
        push(g, stOf(f->type));
        loadTyped(g, f->type, 11, 0, d);
    }
    else if (kind == 1)
    {
        pop(g);
        storeTyped(g, f->type, 11, 0, g.stack.count, false);
    }
    else
    {
        uint32_t d = g.stack.count;
        push(g, SType{skPtr, byRefOf(f->type)});
        stw(g, 11, (int32_t)slotAt(g, d));
    }
}

static Field* fieldTok(G& g, uint32_t token)
{
    Field* f = fieldFromToken(g.a, token, &g.ctx);
    requireLayout(f->owner);
    return f;
}

static void instanceField(G& g, Field* f, int kind)
{
    if (f->isStatic)
        fail("instance access to a static field in", g.m->key);
    if (kind == 1)
    {
        SType v = pop(g);
        (void)v;
        SType o = pop(g);
        uint32_t od = g.stack.count;
        lwz(g, 11, (int32_t)slotAt(g, od));
        if (o.k == skRef)
            nullCheck(g, 11);
        Type* owner = f->owner;
        bool heap = o.k == skRef || o.k == skPtr;
        uint32_t off = f->offset;
        if (owner->kind == kValue && o.k == skRef)
            off += 8;
        g.stack.push(v);
        storeTyped(g, f->type, 11, (int32_t)off, od + 1, heap);
        g.stack.pop();
        return;
    }
    SType o = pop(g);
    uint32_t od = g.stack.count;
    uint32_t off = f->offset;
    if (o.k == skVal)
    {
        if (kind == 2)
            fail("address of a field of a value on the stack in", g.m->key);
        uint32_t t = temp(g, valueSize(o.t));
        copyMem(g, 1, (int32_t)t, 1, (int32_t)slotAt(g, od), valueSize(o.t));
        addi(g, 11, 1, (int32_t)t);
        push(g, stOf(f->type));
        loadTyped(g, f->type, 11, (int32_t)off, od);
        return;
    }
    lwz(g, 11, (int32_t)slotAt(g, od));
    if (o.k == skRef)
    {
        nullCheck(g, 11);
        if (f->owner->kind == kValue)
            off += 8;
    }
    if (kind == 2)
    {
        push(g, SType{skPtr, byRefOf(f->type)});
        addi(g, 11, 11, (int32_t)off);
        stw(g, 11, (int32_t)slotAt(g, od));
        return;
    }
    push(g, stOf(f->type));
    loadTyped(g, f->type, 11, (int32_t)off, od);
}

static void emitRet(G& g)
{
    if (g.retType->kind == kPrim && g.retType->prim == pVoid)
    {
        branch(g, g.epilogue);
        return;
    }
    SType v = pop(g);
    uint32_t s = slotAt(g, g.stack.count);
    SType rs = stOf(g.retType);
    switch (rs.k)
    {
        case skI8:
            load64(g, v, s, 3, 4);
            break;
        case skR4:
        case skR8:
            loadF(g, v, s, 1);
            if (rs.k == skR4 && v.k == skR8)
                put(g, iF(63, 1, 0, 1, 0, 12));
            break;
        case skVal:
        {
            uint32_t size = valueSize(g.retType);
            if (g.hiddenRet)
            {
                lwz(g, 11, (int32_t)g.retPtrSlot);
                copyMem(g, 11, 0, 1, (int32_t)s, size);
            }
            else
            {
                uint32_t t = g.scratch;
                put(g, iD(opAddi, 0, 0, 0));
                stw(g, 0, (int32_t)t);
                stw(g, 0, (int32_t)t + 4);
                uint32_t at = size <= 4 ? 4 - size : 8 - size;
                copyMem(g, 1, (int32_t)(t + at), 1, (int32_t)s, size);
                lwz(g, 3, (int32_t)t);
                lwz(g, 4, (int32_t)t + 4);
                if (size <= 4)
                    mr(g, 3, 4);
            }
            break;
        }
        default:
            lwz(g, 3, (int32_t)s + (v.k == skI8 ? 4 : 0));
            narrowReg(g, g.retType, 3);
            break;
    }
    branch(g, g.epilogue);
}

static void initobj(G& g, Type* t)
{
    SType a = pop(g);
    (void)a;
    lwz(g, 11, (int32_t)slotAt(g, g.stack.count));
    zeroMem(g, 11, 0, valueSize(t));
}

static Prim ldindPrim(uint32_t op)
{
    switch (op)
    {
        case 0x48: return pI2;
        case 0x49: return pU2;
        case 0x4A: return pI4;
        case 0x4B: return pU4;
        case 0x4C: return pI8;
        case 0x4D: return pI;
        case 0x4E: return pR4;
        case 0x4F: return pR8;
        default: return pVoid;
    }
}

static void scanEndianResidue(G& g)
{
    g.endianSwap = 0;
    if (!g.c->w->bigEndian || !g.m->owner->fullName || !sameText(g.m->owner->fullName, "System.Globalization.CharUnicodeInfo"))
        return;
    const uint8_t* il = g.body.il;
    uint32_t n = g.body.ilSize;
    uint32_t pos[4] = {0, 0, 0, 0};
    uint32_t code[4] = {0, 0, 0, 0};
    uint32_t operand[4] = {0, 0, 0, 0};
    uint32_t count = 0;
    uint32_t at = 0;
    while (at < n)
    {
        uint32_t start = at;
        uint32_t op = il[at++];
        if (op == 0xFE)
            op = 0xFE00 | il[at++];
        uint32_t operandAt = at;
        at += operandSize(op, il, at);
        for (uint32_t i = 0; i < 3; ++i)
        {
            pos[i] = pos[i + 1];
            code[i] = code[i + 1];
            operand[i] = operand[i + 1];
        }
        pos[3] = start;
        code[3] = op;
        operand[3] = operandAt;
        if (++count < 4 || code[0] != 0x7E)
            continue;
        Field* f = fieldFromToken(g.a, readU32(g, operand[0]), &g.ctx);
        if (!f->owner->fullName || !sameText(f->owner->fullName, "System.BitConverter") || !sameText(f->name, "IsLittleEndian"))
            continue;
        bool residue = code[1] == 0x26;
        if (code[1] == 0x2C || code[1] == 0x2D)
            residue = il[operand[1]] == 0;
        else if (code[1] == 0x39 || code[1] == 0x3A)
            residue = readU32(g, operand[1]) == 0;
        uint32_t s = code[2];
        bool local = (s >= 0x02 && s <= 0x09) || s == 0x0E || s == 0x11 || s == 0xFE09 || s == 0xFE0C;
        if (!residue || !local)
            continue;
        Prim p = pVoid;
        if (code[3] == 0x28)
        {
            Method* m = methodFromToken(g.a, readU32(g, operand[3]), &g.ctx);
            if (m->margCount == 1 && m->margs[0]->kind == kPrim && (sameText(m->name, "Read") || sameText(m->name, "ReadUnaligned")))
                p = m->margs[0]->prim;
        }
        else
            p = ldindPrim(code[3]);
        if (p == pVoid)
            continue;
        if (!g.endianSwap)
        {
            g.endianSwap = scratchArray<uint8_t>(n + 1);
            zeroBytes(g.endianSwap, n + 1);
        }
        g.endianSwap[pos[3]] = (uint8_t)p;
    }
}

static void emitEndianSwap(G& g, Prim p)
{
    int32_t slot = (int32_t)slotAt(g, g.stack.count - 1);
    switch (p)
    {
        case pI2:
        case pU2:
            put(g, iD(opAddi, 11, 1, slot + 2));
            put(g, iX(3, 0, 11, 790));
            if (p == pI2)
                put(g, iX(3, 3, 0, 922));
            stw(g, 3, slot);
            return;
        case pI4: case pU4: case pI: case pU: case pR4:
            put(g, iD(opAddi, 11, 1, slot));
            put(g, iX(3, 0, 11, 534));
            stw(g, 3, slot);
            return;
        case pI8: case pU8: case pR8:
            put(g, iD(opAddi, 11, 1, slot));
            put(g, iX(3, 0, 11, 534));
            put(g, iD(opAddi, 11, 1, slot + 4));
            put(g, iX(4, 0, 11, 534));
            stw(g, 4, slot);
            stw(g, 3, slot + 4);
            return;
        default:
            return;
    }
}

static void stepOp(G& g, uint32_t at, uint32_t op, uint32_t operandAt, uint32_t next)
{
    const uint8_t* il = g.body.il;
    switch (op)
    {
        case 0x00: return;
        case 0x01: return;
        case 0x02: case 0x03: case 0x04: case 0x05:
            loadHome(g, homeType(g.argTypes[op - 0x02]), g.argOff[op - 0x02]);
            return;
        case 0x06: case 0x07: case 0x08: case 0x09:
            loadHome(g, localType(g, op - 0x06), g.localOff[op - 0x06]);
            return;
        case 0x0A: case 0x0B: case 0x0C: case 0x0D:
            storeHome(g, localType(g, op - 0x0A), g.localOff[op - 0x0A]);
            return;
        case 0x0E:
        case 0xFE09:
        {
            uint32_t i = op == 0x0E ? readU8(g, operandAt) : readU16(g, operandAt);
            if (i >= g.argCount)
                fail("argument index out of range in", g.m->key);
            loadHome(g, g.argTypes[i], g.argOff[i]);
            return;
        }
        case 0x0F:
        case 0xFE0A:
        {
            uint32_t i = op == 0x0F ? readU8(g, operandAt) : readU16(g, operandAt);
            if (i >= g.argCount)
                fail("argument index out of range in", g.m->key);
            uint32_t d = g.stack.count;
            push(g, SType{skPtr, byRefOf(g.argTypes[i])});
            addi(g, 3, 1, (int32_t)g.argOff[i]);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x10:
        case 0xFE0B:
        {
            uint32_t i = op == 0x10 ? readU8(g, operandAt) : readU16(g, operandAt);
            if (i >= g.argCount)
                fail("argument index out of range in", g.m->key);
            storeHome(g, g.argTypes[i], g.argOff[i]);
            return;
        }
        case 0x11:
        case 0xFE0C:
        {
            uint32_t i = op == 0x11 ? readU8(g, operandAt) : readU16(g, operandAt);
            loadHome(g, localType(g, i), g.localOff[i]);
            return;
        }
        case 0x12:
        case 0xFE0D:
        {
            uint32_t i = op == 0x12 ? readU8(g, operandAt) : readU16(g, operandAt);
            uint32_t d = g.stack.count;
            push(g, SType{skPtr, byRefOf(localType(g, i))});
            addi(g, 3, 1, (int32_t)g.localOff[i]);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x13:
        case 0xFE0E:
        {
            uint32_t i = op == 0x13 ? readU8(g, operandAt) : readU16(g, operandAt);
            storeHome(g, localType(g, i), g.localOff[i]);
            return;
        }
        case 0x14:
        {
            uint32_t d = g.stack.count;
            push(g, SType{skRef, g.c->w->object});
            put(g, iD(opAddi, 3, 0, 0));
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x15: case 0x16: case 0x17: case 0x18: case 0x19: case 0x1A: case 0x1B: case 0x1C: case 0x1D: case 0x1E:
        case 0x1F: case 0x20:
        {
            int32_t v = op == 0x1F ? (int32_t)(int8_t)readU8(g, operandAt) : op == 0x20 ? (int32_t)readU32(g, operandAt) : (int32_t)op - 0x16;
            uint32_t d = g.stack.count;
            push(g, SType{skI4, primType(pI4)});
            li32(g, 3, v);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x21:
        {
            uint32_t d = g.stack.count;
            push(g, SType{skI8, primType(pI8)});
            li32(g, 3, (int32_t)readU32(g, operandAt + 4));
            li32(g, 4, (int32_t)readU32(g, operandAt));
            stw(g, 3, (int32_t)slotAt(g, d));
            stw(g, 4, (int32_t)slotAt(g, d) + 4);
            return;
        }
        case 0x22:
        {
            uint32_t d = g.stack.count;
            push(g, SType{skR4, primType(pR4)});
            uint32_t bits = readU32(g, operandAt);
            li32(g, 3, (int32_t)bits);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x23:
        {
            uint32_t d = g.stack.count;
            push(g, SType{skR8, primType(pR8)});
            li32(g, 3, (int32_t)readU32(g, operandAt + 4));
            li32(g, 4, (int32_t)readU32(g, operandAt));
            stw(g, 3, (int32_t)slotAt(g, d));
            stw(g, 4, (int32_t)slotAt(g, d) + 4);
            return;
        }
        case 0x25:
        {
            SType t = topAt(g, 0);
            uint32_t d = g.stack.count;
            push(g, t);
            copyMem(g, 1, (int32_t)slotAt(g, d), 1, (int32_t)slotAt(g, d - 1), stSize(t));
            return;
        }
        case 0x26:
            pop(g);
            return;
        case 0x28: emitCall(g, methodFromToken(g.a, readU32(g, operandAt), &g.ctx), false, false); return;
        case 0x6F: emitCall(g, methodFromToken(g.a, readU32(g, operandAt), &g.ctx), false, true); return;
        case 0x73: emitCall(g, methodFromToken(g.a, readU32(g, operandAt), &g.ctx), true, false); return;
        case 0x29: fail("calli is not supported in", g.m->key);
        case 0x2A:
            emitRet(g);
            g.dead = true;
            return;
        case 0x2B: case 0x38:
        {
            int32_t off = op == 0x2B ? (int32_t)(int8_t)readU8(g, operandAt) : (int32_t)readU32(g, operandAt);
            uint32_t target = (uint32_t)((int32_t)next + off);
            mergeState(g, target);
            if (target <= at)
                gcPoll(g);
            branch(g, g.ilLabel[target]);
            g.dead = true;
            return;
        }
        case 0x2C: case 0x2D: case 0x39: case 0x3A:
        {
            int32_t off = op <= 0x2D ? (int32_t)(int8_t)readU8(g, operandAt) : (int32_t)readU32(g, operandAt);
            uint32_t target = (uint32_t)((int32_t)next + off);
            SType v = pop(g);
            uint32_t s = slotAt(g, g.stack.count);
            if (v.k == skI8)
            {
                lwz(g, 3, (int32_t)s);
                lwz(g, 4, (int32_t)s + 4);
                put(g, iX(3, 3, 4, 444));
            }
            else if (v.k == skR4 || v.k == skR8)
                fail("float used as a condition in", g.m->key);
            else
                lwz(g, 3, (int32_t)s);
            put(g, iD(opCmpi, 0, 3, 0));
            bool whenTrue = op == 0x2D || op == 0x3A;
            condBranch(g, whenTrue ? cNe : cEq, at, target);
            return;
        }
        case 0x2E: case 0x2F: case 0x30: case 0x31: case 0x32: case 0x33: case 0x34: case 0x35: case 0x36: case 0x37:
        case 0x3B: case 0x3C: case 0x3D: case 0x3E: case 0x3F: case 0x40: case 0x41: case 0x42: case 0x43: case 0x44:
        {
            bool shortForm = op <= 0x37;
            int32_t off = shortForm ? (int32_t)(int8_t)readU8(g, operandAt) : (int32_t)readU32(g, operandAt);
            uint32_t target = (uint32_t)((int32_t)next + off);
            uint32_t longOp = shortForm ? op + 0x0D : op;
            Cond c = compareTop(g, longOp, true);
            condBranch(g, c, at, target);
            return;
        }
        case 0x45:
        {
            uint32_t n = readU32(g, operandAt);
            SType v = pop(g);
            (void)v;
            lwz(g, 3, (int32_t)slotAt(g, g.stack.count));
            for (uint32_t k = 0; k < n; ++k)
            {
                uint32_t target = (uint32_t)((int32_t)next + (int32_t)readU32(g, operandAt + 4 + k * 4));
                mergeState(g, target);
                li32(g, 4, (int32_t)k);
                put(g, iX(0, 3, 4, 0));
                if (target <= at)
                {
                    int32_t skip = newLabel(g);
                    branchIf(g, cNe, skip);
                    gcPoll(g);
                    branch(g, g.ilLabel[target]);
                    placeLabel(g, skip);
                    lwz(g, 3, (int32_t)slotAt(g, g.stack.count));
                }
                else
                    branchIf(g, cEq, g.ilLabel[target]);
            }
            return;
        }
        case 0x46: case 0x47: case 0x48: case 0x49: case 0x4A: case 0x4B: case 0x4C: case 0x4D: case 0x4E: case 0x4F:
        case 0x50:
        {
            SType p = pop(g);
            (void)p;
            uint32_t d = g.stack.count;
            lwz(g, 11, (int32_t)slotAt(g, d));
            Type* t = op == 0x50 ? (p.t && p.t->kind == kByRef ? p.t->elem : g.c->w->object) : indType(op);
            if (op == 0x50 && !isRef(t))
                t = g.c->w->object;
            push(g, stOf(t));
            loadTyped(g, t, 11, 0, d);
            return;
        }
        case 0x51: case 0x52: case 0x53: case 0x54: case 0x55: case 0x56: case 0x57: case 0xDF:
        {
            SType v = pop(g);
            SType p = pop(g);
            (void)p;
            uint32_t d = g.stack.count;
            Type* t = op == 0x51 ? g.c->w->object : indType(op);
            lwz(g, 11, (int32_t)slotAt(g, d));
            g.stack.push(p);
            g.stack.push(v);
            storeTyped(g, t, 11, 0, d + 1, false);
            if (op == 0x51)
            {
                lwz(g, 3, (int32_t)slotAt(g, d));
                callAbs(g, g.c->rt.wbAny);
            }
            g.stack.pop();
            g.stack.pop();
            return;
        }
        case 0x58: case 0x59: case 0x5A: case 0x5B: case 0x5C: case 0x5D: case 0x5E: case 0x5F: case 0x60: case 0x61:
        case 0x62: case 0x63: case 0x64:
            arith(g, op);
            return;
        case 0xD6: case 0xD7: case 0xD8: case 0xD9: case 0xDA: case 0xDB:
            ovfArith(g, op);
            return;
        case 0x65: case 0x66:
            unaryOp(g, op);
            return;
        case 0x67: case 0x68: case 0x69: case 0x6A: case 0x6B: case 0x6C: case 0x6D: case 0x6E: case 0x76:
        case 0xD1: case 0xD2: case 0xD3: case 0xE0:
        case 0xB3: case 0xB4: case 0xB5: case 0xB6: case 0xB7: case 0xB8: case 0xB9: case 0xBA: case 0xD4: case 0xD5:
        case 0x82: case 0x83: case 0x84: case 0x85: case 0x86: case 0x87: case 0x88: case 0x89: case 0x8A: case 0x8B:
            convert(g, op);
            return;
        case 0x70:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            SType dst = pop(g);
            SType src = pop(g);
            (void)dst;
            (void)src;
            uint32_t d = g.stack.count;
            lwz(g, 11, (int32_t)slotAt(g, d));
            lwz(g, 12, (int32_t)slotAt(g, d + 1));
            copyMem(g, 11, 0, 12, 0, valueSize(t));
            return;
        }
        case 0x71:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            pop(g);
            uint32_t d = g.stack.count;
            lwz(g, 11, (int32_t)slotAt(g, d));
            push(g, stOf(t));
            loadTyped(g, t, 11, 0, d);
            return;
        }
        case 0x81:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            SType v = pop(g);
            SType p = pop(g);
            uint32_t d = g.stack.count;
            lwz(g, 11, (int32_t)slotAt(g, d));
            g.stack.push(p);
            g.stack.push(v);
            storeTyped(g, t, 11, 0, d + 1, false);
            if (isRef(t) || (t->kind == kValue && containsRefs(t)))
            {
                lwz(g, 3, (int32_t)slotAt(g, d));
                if (isRef(t))
                    callAbs(g, g.c->rt.wbAny);
                else
                {
                    li32(g, 4, (int32_t)valueSize(t));
                    callAbs(g, g.c->rt.wbRange);
                }
            }
            g.stack.pop();
            g.stack.pop();
            return;
        }
        case 0x72:
        {
            uint32_t token = readU32(g, operandAt);
            uint32_t off = token & 0xFFFFFF;
            const uint8_t* us = g.a->userStrings + off;
            uint32_t len;
            uint32_t b0 = us[0];
            uint32_t hdr;
            if ((b0 & 0x80) == 0) { len = b0; hdr = 1; }
            else if ((b0 & 0xC0) == 0x80) { len = ((b0 & 0x3F) << 8) | us[1]; hdr = 2; }
            else { len = ((b0 & 0x1F) << 24) | ((uint32_t)us[1] << 16) | ((uint32_t)us[2] << 8) | us[3]; hdr = 4; }
            uint32_t chars = len / 2;
            uint16_t* buf = scratchArray<uint16_t>(chars + 1);
            for (uint32_t i = 0; i < chars; ++i)
                buf[i] = (uint16_t)le16(us + hdr + i * 2);
            uint32_t addr = g.c->stringLiteral(buf, chars);
            uint32_t d = g.stack.count;
            push(g, SType{skRef, g.c->w->string});
            loadAddr(g, 3, addr);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x74: case 0x75:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            SType v = pop(g);
            (void)v;
            uint32_t d = g.stack.count;
            push(g, SType{skRef, isValueType(t) ? g.c->w->object : t});
            lwz(g, 3, (int32_t)slotAt(g, d));
            if (!t->isObject)
            {
                loadAddr(g, 4, g.c->rtOf(isValueType(t) ? (t->kind == kPrim ? holderOf(t->prim) : t) : t));
                callAbs(g, op == 0x74 ? g.c->rt.castClass : g.c->rt.isInst);
            }
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x79: case 0xA5:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            pop(g);
            uint32_t d = g.stack.count;
            if (op == 0xA5 && !isValueType(t))
            {
                push(g, SType{skRef, t});
                lwz(g, 3, (int32_t)slotAt(g, d));
                loadAddr(g, 4, g.c->rtOf(t));
                callAbs(g, g.c->rt.castClass);
                stw(g, 3, (int32_t)slotAt(g, d));
                return;
            }
            Type* holder = t->kind == kPrim ? holderOf(t->prim) : t;
            lwz(g, 3, (int32_t)slotAt(g, d));
            loadAddr(g, 4, g.c->rtOf(holder));
            callAbs(g, g.c->rt.unbox);
            if (op == 0x79)
            {
                push(g, SType{skPtr, byRefOf(t)});
                stw(g, 3, (int32_t)slotAt(g, d));
                return;
            }
            mr(g, 11, 3);
            push(g, stOf(t));
            loadTyped(g, t, 11, 0, d);
            return;
        }
        case 0x7A:
        {
            pop(g);
            lwz(g, 3, (int32_t)slotAt(g, g.stack.count));
            callAbs(g, g.c->rt.throwObj);
            g.stack.clear();
            g.dead = true;
            return;
        }
        case 0xFE1A:
        {
            uint32_t ci;
            TryRegion* r = regionForHandler(g, at, &ci);
            if (!r)
                fail("rethrow outside a catch in", g.m->key);
            lwz(g, 3, (int32_t)r->exSlot);
            callAbs(g, g.c->rt.throwObj);
            g.stack.clear();
            g.dead = true;
            return;
        }
        case 0x7B: instanceField(g, fieldTok(g, readU32(g, operandAt)), 0); return;
        case 0x7C: instanceField(g, fieldTok(g, readU32(g, operandAt)), 2); return;
        case 0x7D: instanceField(g, fieldTok(g, readU32(g, operandAt)), 1); return;
        case 0x7E:
        {
            Field* f = fieldTok(g, readU32(g, operandAt));
            if (f->owner->fullName && sameText(f->owner->fullName, "System.BitConverter") && sameText(f->name, "IsLittleEndian"))
            {
                uint32_t d = g.stack.count;
                push(g, SType{skI4, primType(pBool)});
                li32(g, 3, g.c->w->bigEndian ? 0 : 1);
                stw(g, 3, (int32_t)slotAt(g, d));
                return;
            }
            if (f->owner->isString && sameText(f->name, "Empty"))
            {
                uint32_t d = g.stack.count;
                push(g, SType{skRef, g.c->w->string});
                loadAddr(g, 3, g.c->stringLiteral(0, 0));
                stw(g, 3, (int32_t)slotAt(g, d));
                return;
            }
            staticAccess(g, f, 0);
            return;
        }
        case 0x7F: staticAccess(g, fieldTok(g, readU32(g, operandAt)), 2); return;
        case 0x80: staticAccess(g, fieldTok(g, readU32(g, operandAt)), 1); return;
        case 0x8C:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            SType v = pop(g);
            uint32_t d = g.stack.count;
            push(g, SType{skRef, g.c->w->object});
            if (!isValueType(t))
                return;
            Type* holder = t->kind == kPrim ? holderOf(t->prim) : t;
            if (holder->kind == kValue && holder->argCount == 1 && sameText(holder->fullName, "System.Nullable`1"))
            {
                Type* inner = holder->args[0];
                Type* ih = inner->kind == kPrim ? holderOf(inner->prim) : inner;
                requireLayout(holder);
                Field* hasValue = 0;
                Field* value = 0;
                for (uint32_t i = 0; i < holder->fields.count; ++i)
                {
                    if (sameText(holder->fields[i]->name, "hasValue"))
                        hasValue = holder->fields[i];
                    else if (sameText(holder->fields[i]->name, "value"))
                        value = holder->fields[i];
                }
                if (!hasValue || !value)
                    fail("Nullable layout not understood in", g.m->key);
                put(g, iD(opLbz, 0, 1, (int32_t)(slotAt(g, d) + hasValue->offset)));
                put(g, iD(opCmpi, 0, 0, 0));
                int32_t isNull = newLabel(g);
                int32_t done = newLabel(g);
                branchIf(g, cEq, isNull);
                loadAddr(g, 3, g.c->rtOf(ih));
                addi(g, 4, 1, (int32_t)(slotAt(g, d) + value->offset));
                li32(g, 5, (int32_t)valueSize(inner));
                callAbs(g, g.c->rt.box);
                branch(g, done);
                placeLabel(g, isNull);
                put(g, iD(opAddi, 3, 0, 0));
                placeLabel(g, done);
                stw(g, 3, (int32_t)slotAt(g, d));
                return;
            }
            g.c->instantiate(holder);
            uint32_t size = valueSize(t);
            uint32_t src = slotAt(g, d);
            if (v.k == skR8 && t->kind == kPrim && t->prim == pR4)
            {
                put(g, iD(opLfd, 1, 1, (int32_t)src));
                put(g, iF(63, 1, 0, 1, 0, 12));
                put(g, iD(opStfs, 1, 1, (int32_t)src));
            }
            uint32_t from = src;
            if (t->kind == kPrim && size < 4)
            {
                uint32_t tmp = temp(g, 4);
                lwz(g, 0, (int32_t)src);
                put(g, iD(size == 1 ? opStb : opSth, 0, 1, (int32_t)tmp));
                from = tmp;
            }
            loadAddr(g, 3, g.c->rtOf(holder));
            addi(g, 4, 1, (int32_t)from);
            li32(g, 5, (int32_t)size);
            callAbs(g, g.c->rt.box);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x8D:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            SType n = pop(g);
            uint32_t d = g.stack.count;
            Type* at2 = arrayOf(t);
            push(g, SType{skRef, at2});
            loadAddr(g, 3, g.c->rtOf(at2));
            lwz(g, 4, (int32_t)slotAt(g, d) + (n.k == skI8 ? 4 : 0));
            li32(g, 5, (int32_t)valueSize(t));
            callAbs(g, g.c->rt.newArr);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x8E:
        {
            pop(g);
            uint32_t d = g.stack.count;
            push(g, SType{skI4, primType(pI)});
            lwz(g, 11, (int32_t)slotAt(g, d));
            nullCheck(g, 11);
            put(g, iD(opLwz, 3, 11, 4));
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0x8F:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            pop(g);
            pop(g);
            uint32_t d = g.stack.count;
            g.stack.push(SType{skRef, 0});
            g.stack.push(SType{skI4, 0});
            elemAddress(g, t, d, d + 1);
            g.stack.pop();
            g.stack.pop();
            push(g, SType{skPtr, byRefOf(t)});
            stw(g, 11, (int32_t)slotAt(g, d));
            return;
        }
        case 0x90: case 0x91: case 0x92: case 0x93: case 0x94: case 0x95: case 0x96: case 0x97: case 0x98: case 0x99:
        case 0x9A: case 0xA3:
        {
            SType idx = pop(g);
            SType arr = pop(g);
            uint32_t d = g.stack.count;
            Type* t;
            if (op == 0xA3)
                t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            else if (op == 0x9A)
                t = arr.t && arr.t->kind == kArray ? arr.t->elem : g.c->w->object;
            else
                t = elemFor(op);
            if (op == 0x9A && !isRef(t))
                t = g.c->w->object;
            g.stack.push(arr);
            g.stack.push(idx);
            elemAddress(g, t, d, d + 1);
            g.stack.pop();
            g.stack.pop();
            push(g, stOf(t));
            loadTyped(g, t, 11, 0, d);
            return;
        }
        case 0x9B: case 0x9C: case 0x9D: case 0x9E: case 0x9F: case 0xA0: case 0xA1: case 0xA2: case 0xA4:
        {
            SType v = pop(g);
            SType idx = pop(g);
            SType arr = pop(g);
            uint32_t d = g.stack.count;
            Type* t;
            if (op == 0xA4)
                t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            else if (op == 0xA2)
                t = g.c->w->object;
            else
                t = elemFor(op);
            g.stack.push(arr);
            g.stack.push(idx);
            g.stack.push(v);
            bool refStore = isRef(t);
            if (refStore)
            {
                lwz(g, 3, (int32_t)slotAt(g, d));
                nullCheck(g, 3);
                lwz(g, 4, (int32_t)slotAt(g, d + 2));
                callAbs(g, g.c->rt.covariant);
            }
            elemAddress(g, t, d, d + 1);
            storeTyped(g, t, 11, 0, d + 2, true);
            g.stack.pop();
            g.stack.pop();
            g.stack.pop();
            return;
        }
        case 0xC2:
        case 0xC6:
            fail("typed references are not supported in", g.m->key);
        case 0xD0:
        {
            uint32_t token = readU32(g, operandAt);
            uint32_t d = g.stack.count;
            push(g, SType{skI4, primType(pI)});
            uint32_t table = token >> 24;
            if (table == tField || (table == tMemberRef && g.a->blob(g.a->col(tMemberRef, token & 0xFFFFFF, 2)).at[0] == 0x06))
            {
                put(g, iD(opAddi, 3, 0, 0));
                stw(g, 3, (int32_t)slotAt(g, d));
                g.stack[d].field = fieldFromToken(g.a, token, &g.ctx);
                return;
            }
            if (table == tMethodDef || table == tMemberRef || table == tMethodSpec)
                fail("ldtoken of a method in", g.m->key);
            Type* t = typeFromToken(g.a, token, &g.ctx);
            Type* rtType = t->kind == kPrim ? holderOf(t->prim) : t;
            loadAddr(g, 3, g.c->rtOf(rtType));
            stw(g, 3, (int32_t)slotAt(g, d));
            g.stack[d].t = t;
            return;
        }
        case 0xDC:
            emitEndFinally(g, at);
            g.dead = true;
            return;
        case 0xDD: case 0xDE:
        {
            int32_t off = op == 0xDE ? (int32_t)(int8_t)readU8(g, operandAt) : (int32_t)readU32(g, operandAt);
            uint32_t target = (uint32_t)((int32_t)next + off);
            g.stack.clear();
            mergeState(g, target);
            emitLeave(g, at, target);
            g.dead = true;
            return;
        }
        case 0xFE00:
            fail("arglist is not supported in", g.m->key);
        case 0xFE01: case 0xFE02: case 0xFE03: case 0xFE04: case 0xFE05:
        {
            Cond c = compareTop(g, op, false);
            uint32_t d = g.stack.count;
            push(g, SType{skI4, primType(pI4)});
            boolFromCond(g, c, slotAt(g, d));
            return;
        }
        case 0xFE06:
        {
            Method* target = methodFromToken(g.a, readU32(g, operandAt), &g.ctx);
            uint32_t d = g.stack.count;
            push(g, SType{skI4, primType(pI)});
            loadAddrOf(g, 3, target);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0xFE07:
        {
            Method* target = methodFromToken(g.a, readU32(g, operandAt), &g.ctx);
            pop(g);
            uint32_t d = g.stack.count;
            push(g, SType{skI4, primType(pI)});
            lwz(g, 3, (int32_t)slotAt(g, d));
            nullCheck(g, 3);
            if (target->owner->isInterface)
            {
                loadAddr(g, 4, g.c->rtOf(target->owner));
                callAbs(g, g.c->rt.iface);
                uint32_t islot = interfaceSlot(target);
                g.c->wantIface(target->owner, islot);
                put(g, iD(opLwz, 3, 3, (int32_t)(islot * 4)));
            }
            else if (target->isVirtual)
            {
                int slot = slotOf(target->owner, target);
                g.c->wantSlot(target->owner, slot);
                put(g, iD(opLwz, 3, 3, 0));
                put(g, iD(opLwz, 3, 3, 12));
                put(g, iD(opLwz, 3, 3, slot * 4));
            }
            else
                loadAddrOf(g, 3, target);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0xFE0F:
        {
            pop(g);
            uint32_t d = g.stack.count;
            push(g, SType{skI4, primType(pU)});
            lwz(g, 3, (int32_t)slotAt(g, d));
            callAbs(g, g.c->rt.localloc);
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        case 0xFE11:
        {
            pop(g);
            SType ex = SType{skI4, primType(pI4)};
            (void)ex;
            uint32_t ci;
            TryRegion* r = regionForHandler(g, at, &ci);
            if (!r)
                fail("endfilter outside a filter in", g.m->key);
            EhClause& cl = g.body.clauses[ci];
            lwz(g, 3, (int32_t)slotAt(g, g.stack.count));
            put(g, iD(opCmpi, 0, 3, 0));
            int32_t no = newLabel(g);
            branchIf(g, cEq, no);
            lwz(g, 3, (int32_t)r->exSlot);
            stw(g, 3, (int32_t)slotAt(g, 0));
            branch(g, g.ilLabel[cl.handlerStart]);
            placeLabel(g, no);
            branch(g, (int32_t)cl.classToken);
            g.stack.clear();
            g.dead = true;
            return;
        }
        case 0xFE12: case 0xFE13: case 0xFE14: case 0xFE1E:
            if (op == 0xFE13)
                g.isVolatile = true;
            return;
        case 0xFE15:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            if (isValueType(t))
                initobj(g, t);
            else
            {
                pop(g);
                lwz(g, 11, (int32_t)slotAt(g, g.stack.count));
                put(g, iD(opAddi, 0, 0, 0));
                put(g, iD(opStw, 0, 11, 0));
            }
            return;
        }
        case 0xFE16:
            g.constrained = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            return;
        case 0xFE17:
        {
            pop(g);
            pop(g);
            pop(g);
            uint32_t d = g.stack.count;
            lwz(g, 3, (int32_t)slotAt(g, d));
            lwz(g, 4, (int32_t)slotAt(g, d + 1));
            lwz(g, 5, (int32_t)slotAt(g, d + 2));
            callAbs(g, g.c->rt.memCopy);
            return;
        }
        case 0xFE18:
        {
            pop(g);
            pop(g);
            pop(g);
            uint32_t d = g.stack.count;
            lwz(g, 3, (int32_t)slotAt(g, d));
            lwz(g, 4, (int32_t)slotAt(g, d + 2));
            callAbs(g, g.c->rt.memZero);
            return;
        }
        case 0xFE1C:
        {
            Type* t = typeFromToken(g.a, readU32(g, operandAt), &g.ctx);
            uint32_t d = g.stack.count;
            push(g, SType{skI4, primType(pU4)});
            li32(g, 3, (int32_t)valueSize(t));
            stw(g, 3, (int32_t)slotAt(g, d));
            return;
        }
        default:
            failf("unsupported opcode", op);
    }
    (void)il;
}

static void collectRegions(G& g)
{
    g.trys.clear();
    g.finallys.clear();
    for (uint32_t i = 0; i < g.body.clauseCount; ++i)
    {
        EhClause& cl = g.body.clauses[i];
        bool joined = false;
        for (uint32_t k = 0; k < g.trys.count; ++k)
        {
            TryRegion& r = g.trys[k];
            if (r.start == cl.tryStart && r.end == cl.tryEnd && r.clauseFirst + r.clauseCount == i)
            {
                ++r.clauseCount;
                joined = true;
                break;
            }
        }
        if (!joined)
        {
            TryRegion r{};
            r.start = cl.tryStart;
            r.end = cl.tryEnd;
            r.clauseFirst = i;
            r.clauseCount = 1;
            r.recvLabel = -1;
            g.trys.push(r);
        }
        if (cl.flags & 6)
        {
            FinallyInfo fi;
            fi.clause = i;
            fi.stateSlot = 0;
            fi.ids = ScratchVec<uint32_t>();
            fi.labels = ScratchVec<int32_t>();
            g.finallys.push(fi);
        }
    }
    for (uint32_t k = 0; k < g.trys.count; ++k)
    {
        TryRegion& r = g.trys[k];
        bool fin = false, other = false;
        for (uint32_t i = 0; i < r.clauseCount; ++i)
        {
            if (g.body.clauses[r.clauseFirst + i].flags & 6)
                fin = true;
            else
                other = true;
        }
        if (fin && other)
            fail("a try region mixes finally with catch clauses in", g.m->key);
    }
}

static void run(G& g)
{
    g.words.clear();
    g.fixes.clear();
    g.labelPos.clear();
    g.labelFixes.clear();
    g.stack.clear();
    g.nextFinId = 0;
    g.constrained = 0;
    uint32_t n = g.body.ilSize;
    g.ilLabel = scratchArray<int32_t>(n + 1);
    for (uint32_t i = 0; i <= n; ++i)
        g.ilLabel[i] = newLabel(g);
    g.states = scratchArray<State>(n + 1);
    zeroBytes(g.states, (n + 1) * (uint32_t)sizeof(State));
    scanEndianResidue(g);
    for (uint32_t i = 0; i < g.body.clauseCount; ++i)
    {
        EhClause& cl = g.body.clauses[i];
        State& h = g.states[cl.handlerStart];
        h.known = true;
        if (cl.flags == 0 || (cl.flags & 1))
        {
            h.depth = 1;
            h.items = scratchArray<SType>(1);
            h.items[0] = SType{skRef, g.c->w->object};
        }
        if (cl.flags & 1)
        {
            State& f = g.states[cl.filterStart];
            f.known = true;
            f.depth = 1;
            f.items = scratchArray<SType>(1);
            f.items[0] = SType{skRef, g.c->w->object};
        }
    }
    if (g.emit)
        for (uint32_t i = 0; i < g.finallys.count; ++i)
        {
            FinallyInfo& fi = g.finallys[i];
            for (uint32_t k = 0; k < fi.labels.count; ++k)
                fi.labels[k] = newLabel(g);
        }
    g.epilogue = newLabel(g);
    prologue(g);
    g.dead = false;
    uint32_t at = 0;
    while (at < n)
    {
        State& s = g.states[at];
        if (g.dead || s.known)
        {
            if (s.known)
            {
                if (!g.dead && g.stack.count != s.depth)
                    fail("IL stack depth differs at a join in", g.m->key);
                g.stack.clear();
                for (uint32_t i = 0; i < s.depth; ++i)
                    g.stack.push(s.items[i]);
            }
            else
                g.stack.clear();
            g.dead = false;
        }
        else
        {
            s.known = true;
            s.depth = g.stack.count;
            s.items = scratchArray<SType>(s.depth + 1);
            for (uint32_t i = 0; i < s.depth; ++i)
                s.items[i] = g.stack[i];
        }
        placeLabel(g, g.ilLabel[at]);
        for (uint32_t k = 0; k < g.trys.count; ++k)
        {
            uint32_t best = 0xFFFFFFFFu;
            for (uint32_t j = 0; j < g.trys.count; ++j)
                if (g.trys[j].start == at && g.trys[j].recvLabel == -1 && (best == 0xFFFFFFFFu || g.trys[j].end > g.trys[best].end))
                    best = j;
            if (best == 0xFFFFFFFFu)
                break;
            g.trys[best].recvLabel = -3;
            pushTry(g, g.trys[best]);
        }
        for (uint32_t j = 0; j < g.trys.count; ++j)
            if (g.trys[j].recvLabel == -3)
                g.trys[j].recvLabel = -4;
        uint32_t op = g.body.il[at];
        uint32_t operandAt = at + 1;
        if (op == 0xFE)
        {
            op = 0xFE00 | g.body.il[at + 1];
            operandAt = at + 2;
        }
        uint32_t next = operandAt + operandSize(op, g.body.il, operandAt);
        g.tempUsed = 0;
        bool wasConstrained = g.constrained != 0;
        if (g.c->diagnostics)
            g.c->diagnostics->instruction = at;
        stepOp(g, at, op, operandAt, next);
        if (g.endianSwap && g.endianSwap[at] && !g.dead)
            emitEndianSwap(g, (Prim)g.endianSwap[at]);
        if (wasConstrained && op != 0xFE16)
            g.constrained = 0;
        if (op != 0xFE13 && op != 0xFE12)
            g.isVolatile = false;
        if (!g.dead && next < n && op != 0xFE16)
        {
        }
        if (!g.dead && next <= n)
        {
            State& ns = g.states[next < n ? next : n];
            if (next < n && ns.known && ns.depth != g.stack.count)
                fail("IL stack depth differs at fallthrough in", g.m->key);
        }
        at = next;
    }
    for (uint32_t j = 0; j < g.trys.count; ++j)
        g.trys[j].recvLabel = -1;
    put(g, 0x00000000u);
    epilogue(g);
    for (uint32_t i = 0; i < g.labelFixes.count; ++i)
    {
        const LabelFix& f = g.labelFixes[i];
        int32_t pos = g.labelPos[(uint32_t)f.label];
        if (pos < 0)
        {
            if (g.emit)
                fail("unplaced label in", g.m->key);
            pos = (int32_t)f.at;
        }
        int32_t disp = (pos - (int32_t)f.at) * 4;
        g.words[f.at] = (g.words[f.at] & 0xFC000003u) | ((uint32_t)disp & 0x03FFFFFCu);
    }
}

static void layoutFrame(G& g)
{
    uint32_t off = 8 + g.outArea;
    off = (off + 7) & ~7u;
    if (g.hasEh)
    {
        g.nvBase = off;
        off += 144 + 72 + 8;
    }
    auto place = [&](Type* t) -> uint32_t {
        uint32_t size = valueSize(t), align = valueAlign(t);
        if (size < 4)
            size = 4;
        if (align < 4)
            align = 4;
        if (t->kind == kPrim && (t->prim == pI8 || t->prim == pU8 || t->prim == pR8))
            align = 8;
        off = (off + align - 1) & ~(align - 1);
        uint32_t at = off;
        off += (size + 3) & ~3u;
        return at;
    };
    for (uint32_t i = 0; i < g.argCount; ++i)
        g.argOff[i] = place(g.argTypes[i]);
    for (uint32_t i = 0; i < g.localCount; ++i)
        g.localOff[i] = place(g.localTypes[i]);
    off = (off + 7) & ~7u;
    for (uint32_t k = 0; k < g.trys.count; ++k)
    {
        g.trys[k].frame = off;
        off += 24;
        g.trys[k].exSlot = off;
        off += 8;
    }
    for (uint32_t k = 0; k < g.finallys.count; ++k)
    {
        g.finallys[k].stateSlot = off;
        off += 8;
    }
    g.retPtrSlot = off;
    off += 8;
    g.scratch = off;
    off += 16;
    g.tempBase = off;
    off += (g.tempMax + 7) & ~7u;
    off = (off + 7) & ~7u;
    for (uint32_t d = 0; d < 256; ++d)
    {
        g.slotOff[d] = off;
        if (d < g.maxDepth)
            off += g.slotSize[d] ? g.slotSize[d] : 8;
    }
    g.frameSize = (off + 15) & ~15u;
    if (g.frameSize > 32760)
        fail("stack frame too large in", g.m->key);
}

void compileMethod(Compiler& c, Method* m)
{
    if (m->owner->isDelegate && sameText(m->name, "Invoke"))
    {
        G g{};
        g.c = &c;
        g.m = m;
        emitDelegateInvoke(g);
        c.methodsCompiled++;
        return;
    }
    if (!m->asmb->col(tMethodDef, m->row, 0))
    {
        G g{};
        g.c = &c;
        g.m = m;
        g.emit = true;
        if (c.diagnostics)
            c.diagnostics->unavailable(m);
        Text what;
        what.add("runtime method missing on Wii U: ");
        what.add(fullName(m->owner));
        what.add("::");
        what.add(m->name);
        put(g, iD(opStwu, 1, 1, -16));
        put(g, 0x7C0802A6u);
        stw(g, 0, 20);
        loadAddr(g, 3, c.dataText(what.intern()));
        callAbs(g, c.rt.stubFail);
        put(g, 0x7FE00008u);
        uint32_t base = c.out.code.count * 4;
        m->codeOffset = base;
        for (uint32_t i = 0; i < g.words.count; ++i)
            c.out.code.push(g.words[i]);
        for (uint32_t i = 0; i < g.fixes.count; ++i)
        {
            Fix f = g.fixes[i];
            f.at += base;
            c.out.codeFix.push(f);
        }
        return;
    }
    G g{};
    g.c = &c;
    g.m = m;
    g.a = m->asmb;
    g.ctx = ctxOf(m);
    g.body = m->asmb->body(m->row);
    g.hasEh = g.body.clauseCount != 0;
    g.retType = m->ret;
    g.hiddenRet = m->ret->kind == kValue && valueSize(m->ret) > 8;
    g.argCount = m->paramCount + (m->hasThis ? 1 : 0);
    g.argTypes = scratchArray<Type*>(g.argCount + 1);
    g.argOff = scratchArray<uint32_t>(g.argCount + 1);
    uint32_t ai = 0;
    if (m->hasThis)
        g.argTypes[ai++] = m->owner->kind == kValue ? byRefOf(m->owner) : m->owner;
    for (uint32_t i = 0; i < m->paramCount; ++i)
        g.argTypes[ai++] = m->params[i];
    if (g.body.localSig)
    {
        Blob b = g.a->blob(g.a->col(tStandAloneSig, g.body.localSig & 0xFFFFFF, 0));
        SigReader r{b.at, b.at + b.size};
        if (r.byte() != 0x07)
            fail("bad local signature in", m->key);
        g.localCount = r.compressed();
        g.localTypes = scratchArray<Type*>(g.localCount + 1);
        g.localOff = scratchArray<uint32_t>(g.localCount + 1);
        for (uint32_t i = 0; i < g.localCount; ++i)
        {
            while (r.peek() == 0x45 || r.peek() == 0x1F || r.peek() == 0x20)
            {
                uint8_t e = r.byte();
                if (e != 0x45)
                    r.typeDefOrRef();
            }
            g.localTypes[i] = typeFromSig(r, g.a, &g.ctx);
        }
    }
    collectRegions(g);
    g.emit = false;
    g.outArea = 64;
    g.tempMax = 0;
    for (uint32_t i = 0; i < 256; ++i)
        g.slotSize[i] = 0;
    g.maxDepth = 0;
    layoutFrame(g);
    run(g);
    layoutFrame(g);
    g.emit = true;
    g.fixes.clear();
    run(g);
    uint32_t base = c.out.code.count * 4;
    m->codeOffset = base;
    for (uint32_t i = 0; i < g.words.count; ++i)
        c.out.code.push(g.words[i]);
    for (uint32_t i = 0; i < g.fixes.count; ++i)
    {
        Fix f = g.fixes[i];
        f.at += base;
        c.out.codeFix.push(f);
    }
    c.methodsCompiled++;
    c.ilBytes += g.body.ilSize;
}

}
