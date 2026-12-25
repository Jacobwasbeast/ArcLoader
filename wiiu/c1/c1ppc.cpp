#include "c1target.h"

namespace c1
{

namespace
{

enum PpcOp
{
    opAddi = 14, opAddis = 15, opLwz = 32, opLbz = 34, opLhz = 40, opLha = 42, opStw = 36, opStwu = 37, opStb = 38, opSth = 44,
    opLfs = 48, opLfd = 50, opStfs = 52, opStfd = 54, opOri = 24, opXoris = 27, opAndi = 28, opSubfic = 8, opCmpli = 10, opCmpi = 11,
    opLmw = 46, opStmw = 47
};

const uint32_t kMflr0 = 0x7C0802A6u;
const uint32_t kMtlr0 = 0x7C0803A6u;
const uint32_t kBlr = 0x4E800020u;
const uint32_t kSync = 0x7C0004ACu;
const uint32_t kTrap = 0x7FE00008u;
const uint32_t kBctrl = 0x4E800421u;
const uint32_t kBctr = 0x4E800420u;
const uint32_t kMtctr12 = 0x7D8903A6u;
const uint32_t kNop = 0x60000000u;

uint32_t iD(uint32_t op, uint32_t rt, uint32_t ra, int32_t d)
{
    return (op << 26) | (rt << 21) | (ra << 16) | ((uint32_t)d & 0xFFFF);
}

uint32_t iX(uint32_t rt, uint32_t ra, uint32_t rb, uint32_t xo)
{
    return (31u << 26) | (rt << 21) | (ra << 16) | (rb << 11) | (xo << 1);
}

uint32_t iF(uint32_t op, uint32_t frt, uint32_t fra, uint32_t frb, uint32_t frc, uint32_t xo)
{
    return (op << 26) | (frt << 21) | (fra << 16) | (frb << 11) | (frc << 6) | (xo << 1);
}

uint32_t iRlwinm(uint32_t ra, uint32_t rs, uint32_t sh, uint32_t mb, uint32_t me)
{
    return (21u << 26) | (rs << 21) | (ra << 16) | (sh << 11) | (mb << 6) | (me << 1);
}

uint32_t signWord(uint32_t to, uint32_t from) { return iX(from, to, 0, 824) | (31u << 11); }
uint32_t roundSingle(uint32_t f) { return iF(63, f, 0, f, 0, 12); }

uint32_t ha(uint32_t v)
{
    return ((v >> 16) + ((v & 0x8000) ? 1 : 0)) & 0xFFFF;
}

void checkOff(int32_t off)
{
    if (off < -32768 || off > 32767)
        fail("stack frame too large to address");
}

void lwz(G& g, uint32_t rt, int32_t off, uint32_t ra = 1)
{
    checkOff(off);
    put(g, iD(opLwz, rt, ra, off));
}

void stw(G& g, uint32_t rs, int32_t off, uint32_t ra = 1)
{
    checkOff(off);
    put(g, iD(opStw, rs, ra, off));
}

void condBits(Cond c, uint32_t* bo, uint32_t* bi)
{
    switch (c)
    {
        case cEq: case cFEq: *bo = 12; *bi = 2; return;
        case cNe: case cFNotEq: *bo = 4; *bi = 2; return;
        case cLt: case cLtU: case cFLt: *bo = 12; *bi = 0; return;
        case cGe: case cGeU: case cFNotLt: *bo = 4; *bi = 0; return;
        case cGt: case cGtU: case cFGt: *bo = 12; *bi = 1; return;
        case cLe: case cLeU: case cFNotGt: *bo = 4; *bi = 1; return;
        default: fail("condition not available on PowerPC");
    }
}

void loadPair(G& g, const SType& s, uint32_t off, uint32_t hi, uint32_t lo)
{
    if (s.k == skI8)
    {
        lwz(g, hi, (int32_t)off);
        lwz(g, lo, (int32_t)off + 4);
        return;
    }
    lwz(g, lo, (int32_t)off);
    put(g, signWord(hi, lo));
}

void storePair(G& g, uint32_t off)
{
    stw(g, 3, (int32_t)off);
    stw(g, 4, (int32_t)off + 4);
}

void overflowIf(G& g, Cond c)
{
    throwIf(g, c, 4);
}

class PowerPc : public Target
{
public:
    constexpr PowerPc()
    {
        name = "Wii U";
        pointerSize = 4;
        arrayLength = 4;
        arrayData = 8;
        tryFrameSize = 24;
        outStart = 8;
        frameSave = 0;
        ehSave = 224;
        resultSize = 8;
        argSave = 96;
        jumpRange = 0x2000000;
        farJumpWords = 4;
        bigEndian = true;
        rt = RtLayout{0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52};
    }

    uint32_t jumpWord() const { return 0x48000000u; }

    uint32_t patchJump(uint32_t word, int32_t bytes) const
    {
        return (word & 0xFC000003u) | ((uint32_t)bytes & 0x03FFFFFCu);
    }

    uint32_t link(uint32_t word, LinkKind kind, uint32_t here, uint32_t to) const
    {
        switch (kind)
        {
            case fxCall: return patchJump(word, (int32_t)(to - here));
            case fxAddrHigh: return (word & 0xFFFF0000u) | ha(to);
            default: return (word & 0xFFFF0000u) | (to & 0xFFFF);
        }
    }

    uint32_t emptyWord() const { return kNop; }

    void farJump(Compiler& c, uint32_t at, uint32_t addr, Method* m) const
    {
        uint32_t* words = c.out.code.items + at / 4;
        words[0] = iD(opAddis, 12, 0, 0);
        words[1] = iD(opAddi, 12, 12, 0);
        words[2] = kMtctr12;
        words[3] = kBctr;
        c.out.codeFix.push(Fix{at, fxAddrHigh, addr, m});
        c.out.codeFix.push(Fix{at + 4, fxAddrLow, addr, m});
    }

    void skipIf(G& g, Cond c, bool whenTrue, uint32_t words) const
    {
        uint32_t bo, bi;
        condBits(c, &bo, &bi);
        if (!whenTrue)
            bo = bo == 12 ? 4 : 12;
        put(g, (16u << 26) | (bo << 21) | (bi << 16) | ((words * 4 + 4) & 0xFFFC));
    }

    void call(G& g, uint32_t addr, Method* m) const
    {
        g.fixes.push(Fix{g.words.count * 4, fxCall, addr, m});
        put(g, 0x48000001u);
    }

    void callRegister(G& g, uint32_t reg) const
    {
        put(g, (31u << 26) | (reg << 21) | (9u << 16) | (467u << 1));
        put(g, kBctrl);
    }

    void callVariadic(G& g, uint32_t addr) const
    {
        put(g, (19u << 26) | (6u << 21) | (6u << 16) | (6u << 11) | (193u << 1));
        call(g, addr, 0);
    }

    void trap(G& g) const { put(g, kTrap); }

    void constant(G& g, uint32_t reg, int32_t value) const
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

    void address(G& g, uint32_t reg, uint32_t addr, Method* m) const
    {
        g.fixes.push(Fix{g.words.count * 4, fxAddrHigh, addr, m});
        put(g, iD(opAddis, reg, 0, (int32_t)ha(addr)));
        g.fixes.push(Fix{g.words.count * 4, fxAddrLow, addr, m});
        put(g, iD(opAddi, reg, reg, (int32_t)(addr & 0xFFFF)));
    }

    void addImm(G& g, uint32_t rt, uint32_t ra, int32_t value) const
    {
        checkOff(value);
        put(g, iD(opAddi, rt, ra, value));
    }

    void move(G& g, uint32_t to, uint32_t from) const
    {
        if (to != from)
            put(g, iX(from, to, from, 444));
    }

    void threadBase(G& g, uint32_t reg) const { put(g, iRlwinm(reg, 1, 0, 0, 11)); }

    void fence(G& g, Fence kind) const
    {
        if (kind == fnFull)
            put(g, kSync);
    }

    void loadInt(G& g, uint32_t reg, int32_t off, uint32_t base) const { lwz(g, reg, off, base); }
    void storeInt(G& g, uint32_t reg, int32_t off, uint32_t base) const { stw(g, reg, off, base); }
    void loadPointer(G& g, uint32_t reg, int32_t off, uint32_t base) const { lwz(g, reg, off, base); }
    void storePointer(G& g, uint32_t reg, int32_t off, uint32_t base) const { stw(g, reg, off, base); }
    void loadState(G& g, uint32_t reg, uint32_t base) const { put(g, iD(opLbz, reg, base, 0)); }
    void loadByte(G& g, uint32_t reg, int32_t off, uint32_t base) const { put(g, iD(opLbz, reg, base, off)); }

    void storeSmall(G& g, uint32_t size, uint32_t reg, int32_t off, uint32_t base) const
    {
        put(g, iD(size == 1 ? opStb : size == 2 ? opSth : opStw, reg, base, off));
    }

    void storeLongConstant(G& g, uint32_t dst, uint64_t bits) const
    {
        constant(g, 3, (int32_t)(bits >> 32));
        constant(g, 4, (int32_t)bits);
        storePair(g, dst);
    }

    void loadPrimitive(G& g, Type* t, uint32_t base, int32_t off, uint32_t dst) const
    {
        switch (t->kind == kPrim ? t->prim : pI)
        {
            case pBool: case pU1: put(g, iD(opLbz, 3, base, off)); break;
            case pI1: put(g, iD(opLbz, 3, base, off)); put(g, iX(3, 3, 0, 954)); break;
            case pChar: case pU2: put(g, iD(opLhz, 3, base, off)); break;
            case pI2: put(g, iD(opLha, 3, base, off)); break;
            case pI8: case pU8:
                put(g, iD(opLwz, 3, base, off));
                put(g, iD(opLwz, 4, base, off + 4));
                storePair(g, dst);
                return;
            case pR4: put(g, iD(opLfs, 1, base, off)); put(g, iD(opStfs, 1, 1, (int32_t)dst)); return;
            case pR8: put(g, iD(opLfd, 1, base, off)); put(g, iD(opStfd, 1, 1, (int32_t)dst)); return;
            default: put(g, iD(opLwz, 3, base, off)); break;
        }
        stw(g, 3, (int32_t)dst);
    }

    void storePrimitive(G& g, Type* t, SK from, uint32_t src, uint32_t base, int32_t off) const
    {
        Prim p = t->kind == kPrim ? t->prim : pI;
        switch (p)
        {
            case pI8: case pU8:
                lwz(g, 3, (int32_t)src);
                lwz(g, 4, (int32_t)src + 4);
                put(g, iD(opStw, 3, base, off));
                put(g, iD(opStw, 4, base, off + 4));
                return;
            case pR4: case pR8:
                loadFloat(g, from, src, 1, p == pR4 ? skR4 : skR8);
                put(g, iD(p == pR4 ? opStfs : opStfd, 1, base, off));
                return;
            default:
                lwz(g, 3, (int32_t)(src + lowHalf(from)));
                put(g, iD(primSize(p) == 1 ? opStb : primSize(p) == 2 ? opSth : opStw, 3, base, off));
                return;
        }
    }

    void loadFloat(G& g, SK from, uint32_t src, uint32_t f, SK as) const
    {
        if (from != skR4 && from != skR8)
            fail("float operation on a non-float value in", g.m->key);
        put(g, iD(from == skR4 ? opLfs : opLfd, f, 1, (int32_t)src));
        if (as == skR4 && from == skR8)
            put(g, roundSingle(f));
    }

    void storeFloat(G& g, SK as, uint32_t f, uint32_t dst) const
    {
        put(g, iD(as == skR4 ? opStfs : opStfd, f, 1, (int32_t)dst));
    }

    void copySmall(G& g, uint32_t dstReg, int32_t dstOff, uint32_t srcReg, int32_t srcOff, uint32_t size) const
    {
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

    void zeroSmall(G& g, uint32_t dstReg, int32_t dstOff, uint32_t size) const
    {
        constant(g, 0, 0);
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

    void cardMark(G& g, uint32_t reg) const
    {
        address(g, 12, g.c->rt.cardTable, 0);
        lwz(g, 12, 0, 12);
        put(g, iRlwinm(0, reg, 32 - 9, 9, 31));
        put(g, iX(12, 12, 0, 266));
        constant(g, 0, 1);
        put(g, iD(opStb, 0, 12, 0));
    }

    void narrow(G& g, Prim p, uint32_t reg) const
    {
        switch (p)
        {
            case pBool: case pU1: put(g, iD(opAndi, reg, reg, 0xFF)); return;
            case pI1: put(g, iX(reg, reg, 0, 954)); return;
            case pChar: case pU2: put(g, iD(opAndi, reg, reg, 0xFFFF)); return;
            case pI2: put(g, iX(reg, reg, 0, 922)); return;
            default: return;
        }
    }

    void compareConstant(G& g, uint32_t reg, int32_t value) const { put(g, iD(opCmpi, 0, reg, value)); }
    void compareNull(G& g, uint32_t reg) const { put(g, iD(opCmpi, 0, reg, 0)); }
    void compareInts(G& g, uint32_t a, uint32_t b, bool isUnsigned) const { put(g, iX(0, a, b, isUnsigned ? 32u : 0u)); }
    void comparePointers(G& g, uint32_t a, uint32_t b) const { compareInts(g, a, b, true); }

    void compareLongs(G& g, const SType& a, uint32_t sa, const SType& b, uint32_t sb, bool isUnsigned) const
    {
        loadPair(g, a, sa, 3, 4);
        loadPair(g, b, sb, 5, 6);
        compareInts(g, 3, 5, isUnsigned);
        skipIf(g, cNe, true, 1);
        compareInts(g, 4, 6, true);
    }

    Cond compareFloats(G& g, const SType& a, uint32_t sa, const SType& b, uint32_t sb, Cond c, bool unordered) const
    {
        loadFloat(g, a.k, sa, 1, skR8);
        loadFloat(g, b.k, sb, 2, skR8);
        put(g, (63u << 26) | (0u << 23) | (1u << 16) | (2u << 11));
        auto merge = [&](uint32_t bit, uint32_t other) { put(g, (19u << 26) | (bit << 21) | (bit << 16) | (other << 11) | (449u << 1)); };
        switch (c)
        {
            case cNe: return cFNotEq;
            case cLt: if (unordered) merge(0, 3); return cFLt;
            case cGt: if (unordered) merge(1, 3); return cFGt;
            case cGe: if (unordered) return cFNotLt; merge(1, 2); return cFGt;
            case cLe: if (unordered) return cFNotGt; merge(0, 2); return cFLt;
            default: return cFEq;
        }
    }

    void testLong(G& g, uint32_t src) const
    {
        lwz(g, 3, (int32_t)src);
        lwz(g, 4, (int32_t)src + 4);
        put(g, iX(3, 3, 4, 444));
        compareConstant(g, 3, 0);
    }

    void boolResult(G& g, Cond c, uint32_t dst) const
    {
        constant(g, 3, 1);
        skipIf(g, c, true, 1);
        constant(g, 3, 0);
        stw(g, 3, (int32_t)dst);
    }

    void arithFloat(G& g, uint32_t op, SK k, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const
    {
        loadFloat(g, a.k, sa, 1, skR8);
        loadFloat(g, b.k, sb, 2, skR8);
        bool single = k == skR4;
        uint32_t fop = single ? 59 : 63;
        switch (op)
        {
            case 0x58: put(g, iF(fop, 1, 1, 2, 0, 21)); break;
            case 0x59: put(g, iF(fop, 1, 1, 2, 0, 20)); break;
            case 0x5A: put(g, iF(fop, 1, 1, 0, 2, 25)); break;
            case 0x5B: put(g, iF(fop, 1, 1, 2, 0, 18)); break;
            case 0x5D: call(g, single ? g.c->rt.fmodf : g.c->rt.fmod, 0); break;
            default: failf("unsupported float operator", op);
        }
        storeFloat(g, k, 1, sa);
    }

    void arithLong(G& g, uint32_t op, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const
    {
        const Runtime& r = g.c->rt;
        loadPair(g, a, sa, 3, 4);
        if (op == 0x62 || op == 0x63 || op == 0x64)
        {
            lwz(g, 5, (int32_t)(sb + lowHalf(b.k)));
            call(g, op == 0x62 ? r.shlI8 : op == 0x63 ? r.shrI8 : r.shrU8, 0);
            storePair(g, sa);
            return;
        }
        loadPair(g, b, sb, 5, 6);
        switch (op)
        {
            case 0x58: put(g, iX(4, 4, 6, 10)); put(g, iX(3, 3, 5, 138)); break;
            case 0x59: put(g, iX(4, 6, 4, 8)); put(g, iX(3, 5, 3, 136)); break;
            case 0x5A: call(g, r.mulI8, 0); break;
            case 0x5B: call(g, r.divI8, 0); break;
            case 0x5C: call(g, r.divU8, 0); break;
            case 0x5D: call(g, r.remI8, 0); break;
            case 0x5E: call(g, r.remU8, 0); break;
            case 0x5F: put(g, iX(3, 3, 5, 28)); put(g, iX(4, 4, 6, 28)); break;
            case 0x60: put(g, iX(3, 3, 5, 444)); put(g, iX(4, 4, 6, 444)); break;
            case 0x61: put(g, iX(3, 3, 5, 316)); put(g, iX(4, 4, 6, 316)); break;
            default: failf("unsupported long operator", op);
        }
        storePair(g, sa);
    }

    void arithInt(G& g, uint32_t op, uint32_t sa, uint32_t sb) const
    {
        const Runtime& r = g.c->rt;
        lwz(g, 3, (int32_t)sa);
        lwz(g, 4, (int32_t)sb);
        if (op >= 0x62 && op <= 0x64)
            put(g, iD(opAndi, 4, 4, 31));
        switch (op)
        {
            case 0x58: put(g, iX(3, 3, 4, 266)); break;
            case 0x59: put(g, iX(3, 4, 3, 40)); break;
            case 0x5A: put(g, iX(3, 3, 4, 235)); break;
            case 0x5B: call(g, r.divI4, 0); break;
            case 0x5C: call(g, r.divU4, 0); break;
            case 0x5D: call(g, r.remI4, 0); break;
            case 0x5E: call(g, r.remU4, 0); break;
            case 0x5F: put(g, iX(3, 3, 4, 28)); break;
            case 0x60: put(g, iX(3, 3, 4, 444)); break;
            case 0x61: put(g, iX(3, 3, 4, 316)); break;
            case 0x62: put(g, iX(3, 3, 4, 24)); break;
            case 0x63: put(g, iX(3, 3, 4, 792)); break;
            case 0x64: put(g, iX(3, 3, 4, 536)); break;
            default: failf("unsupported integer operator", op);
        }
        stw(g, 3, (int32_t)sa);
    }

    void checkedLong(G& g, uint32_t op, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const
    {
        const Runtime& r = g.c->rt;
        uint32_t helpers[] = {r.addOvfI8, r.addOvfU8, r.mulOvfI8, r.mulOvfU8, r.subOvfI8, r.subOvfU8};
        loadPair(g, a, sa, 3, 4);
        loadPair(g, b, sb, 5, 6);
        call(g, helpers[op - 0xD6], 0);
        storePair(g, sa);
    }

    void checkedInt(G& g, uint32_t op, uint32_t sa, uint32_t sb) const
    {
        lwz(g, 3, (int32_t)sa);
        lwz(g, 4, (int32_t)sb);
        switch (op)
        {
            case 0xD6:
                put(g, iX(5, 3, 4, 266));
                put(g, iX(3, 6, 5, 316));
                put(g, iX(4, 7, 5, 316));
                put(g, iX(6, 6, 7, 28));
                move(g, 3, 5);
                compareConstant(g, 6, 0);
                overflowIf(g, cLt);
                break;
            case 0xD7:
                put(g, iX(5, 3, 4, 10));
                constant(g, 6, 0);
                put(g, iX(6, 6, 0, 202));
                move(g, 3, 5);
                compareConstant(g, 6, 0);
                overflowIf(g, cNe);
                break;
            case 0xD8:
                put(g, iX(5, 3, 4, 75));
                put(g, iX(3, 3, 4, 235));
                put(g, signWord(6, 3));
                compareInts(g, 5, 6, false);
                overflowIf(g, cNe);
                break;
            case 0xD9:
                put(g, iX(5, 3, 4, 11));
                put(g, iX(3, 3, 4, 235));
                compareConstant(g, 5, 0);
                overflowIf(g, cNe);
                break;
            case 0xDA:
                put(g, iX(5, 4, 3, 40));
                put(g, iX(3, 6, 4, 316));
                put(g, iX(3, 7, 5, 316));
                put(g, iX(6, 6, 7, 28));
                move(g, 3, 5);
                compareConstant(g, 6, 0);
                overflowIf(g, cLt);
                break;
            default:
                compareInts(g, 3, 4, true);
                overflowIf(g, cLtU);
                put(g, iX(3, 4, 3, 40));
                break;
        }
        stw(g, 3, (int32_t)sa);
    }

    void unary(G& g, uint32_t op, SK k, uint32_t slot) const
    {
        bool negate = op == 0x65;
        if (k == skR4 || k == skR8)
        {
            loadFloat(g, k, slot, 1, k);
            put(g, iF(63, 1, 0, 1, 0, 40));
            storeFloat(g, k, 1, slot);
            return;
        }
        if (k == skI8)
        {
            lwz(g, 3, (int32_t)slot);
            lwz(g, 4, (int32_t)slot + 4);
            if (negate)
                negatePair(g);
            else
            {
                put(g, iX(3, 3, 3, 124));
                put(g, iX(4, 4, 4, 124));
            }
            storePair(g, slot);
            return;
        }
        lwz(g, 3, (int32_t)slot);
        put(g, negate ? iX(3, 3, 0, 104) : iX(3, 3, 3, 124));
        stw(g, 3, (int32_t)slot);
    }

    void absolute(G& g, SK k, uint32_t slot) const
    {
        if (k == skR4 || k == skR8)
        {
            loadFloat(g, k, slot, 1, k);
            put(g, iF(63, 1, 0, 1, 0, 264));
            storeFloat(g, k, 1, slot);
            return;
        }
        lwz(g, 3, (int32_t)slot);
        if (k == skI8)
        {
            lwz(g, 4, (int32_t)slot + 4);
            compareConstant(g, 3, 0);
            skipIf(g, cGe, true, 2);
            negatePair(g);
            storePair(g, slot);
            return;
        }
        constant(g, 4, (int32_t)0x80000000u);
        compareInts(g, 3, 4, false);
        overflowIf(g, cEq);
        compareConstant(g, 3, 0);
        skipIf(g, cGe, true, 1);
        put(g, iX(3, 3, 0, 104));
        stw(g, 3, (int32_t)slot);
    }

    void toFloat(G& g, Prim to, bool srcUnsigned, const SType& a, uint32_t slot) const
    {
        if (a.k == skR4 || a.k == skR8)
            loadFloat(g, a.k, slot, 1, skR8);
        else if (a.k == skI8)
        {
            lwz(g, 3, (int32_t)slot);
            lwz(g, 4, (int32_t)slot + 4);
            call(g, srcUnsigned ? g.c->rt.u8ToR8 : g.c->rt.i8ToR8, 0);
        }
        else
        {
            lwz(g, 3, (int32_t)slot);
            intToDouble(g, 3, srcUnsigned, 1);
        }
        if (to == pR4)
            put(g, roundSingle(1));
        storeFloat(g, to == pR4 ? skR4 : skR8, 1, slot);
    }

    void toLong(G& g, uint32_t op, Prim to, bool checked, bool srcUnsigned, const SType& a, uint32_t slot) const
    {
        if (a.k == skR4 || a.k == skR8)
        {
            const Runtime& r = g.c->rt;
            loadFloat(g, a.k, slot, 1, skR8);
            if (checked)
                call(g, to == pI8 ? r.d2i8Ovf : r.d2u8Ovf, 0);
            else
                call(g, to == pI8 ? r.d2i8 : r.d2u8, 0);
        }
        else if (a.k == skI8)
        {
            lwz(g, 3, (int32_t)slot);
            lwz(g, 4, (int32_t)slot + 4);
            if (checked && srcUnsigned == (to == pI8))
            {
                compareConstant(g, 3, 0);
                overflowIf(g, cLt);
            }
        }
        else
        {
            lwz(g, 4, (int32_t)slot);
            bool zero = srcUnsigned || a.k == skPtr || to == pU8;
            if (zero && checked && !srcUnsigned && to == pU8)
            {
                compareConstant(g, 4, 0);
                overflowIf(g, cLt);
            }
            if (zero && (op != 0x6A || srcUnsigned))
                constant(g, 3, 0);
            else
                put(g, signWord(3, 4));
        }
        storePair(g, slot);
    }

    void toInt(G& g, Prim to, bool checked, bool srcUnsigned, const SType& a, uint32_t slot) const
    {
        const Runtime& r = g.c->rt;
        bool fromFloat = a.k == skR4 || a.k == skR8;
        bool fromLong = a.k == skI8;
        if (fromFloat && checked)
        {
            loadFloat(g, a.k, slot, 1, skR8);
            call(g, r.d2i8Ovf, 0);
            storePair(g, slot);
            fromFloat = false;
            fromLong = true;
            srcUnsigned = false;
        }
        if (fromFloat)
        {
            loadFloat(g, a.k, slot, 1, skR8);
            call(g, to == pU4 || to == pU ? r.d2u4 : r.d2i4, 0);
        }
        else if (fromLong && checked)
        {
            lwz(g, 3, (int32_t)slot);
            lwz(g, 4, (int32_t)slot + 4);
            bool destSigned = to == pI4 || to == pI || to == pI1 || to == pI2;
            if (destSigned && !srcUnsigned)
            {
                put(g, signWord(5, 4));
                compareInts(g, 3, 5, false);
                overflowIf(g, cNe);
            }
            else
            {
                compareConstant(g, 3, 0);
                overflowIf(g, cNe);
                srcUnsigned = true;
            }
            move(g, 3, 4);
        }
        else
            lwz(g, 3, (int32_t)(slot + lowHalf(a.k)));
        if (checked && !fromFloat)
            checkRange(g, to, srcUnsigned);
        narrow(g, to, 3);
        stw(g, 3, (int32_t)slot);
    }

    void hashPrimitive(G& g, Prim p, uint32_t src, uint32_t dst) const
    {
        lwz(g, 3, (int32_t)src);
        if (primSize(p) == 8)
        {
            lwz(g, 4, (int32_t)src + 4);
            put(g, iX(4, 3, 3, 316));
        }
        else if (p == pChar)
        {
            put(g, iRlwinm(4, 3, 16, 0, 15));
            put(g, iX(3, 3, 4, 444));
        }
        stw(g, 3, (int32_t)dst);
    }

    void swapBytes(G& g, Prim p, uint32_t at) const
    {
        int32_t slot = (int32_t)at;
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

    void elementAddress(G& g, uint32_t es) const
    {
        if (es == 2 || es == 4 || es == 8)
            put(g, iRlwinm(4, 4, es == 2 ? 1 : es == 4 ? 2 : 3, 0, es == 2 ? 30 : es == 4 ? 29 : 28));
        else if (es != 1)
        {
            constant(g, 0, (int32_t)es);
            put(g, iX(4, 4, 0, 235));
        }
        put(g, iX(11, 11, 4, 266));
        addImm(g, 11, 11, (int32_t)arrayData);
    }

    void loadChar(G& g, uint32_t chars) const
    {
        put(g, iX(4, 4, 4, 266));
        put(g, iX(11, 11, 4, 266));
        put(g, iD(opLhz, 3, 11, (int32_t)chars));
    }

    void scalePointer(G& g, uint32_t size, SK index, uint32_t slot, uint32_t indexSlot, bool subtract) const
    {
        lwz(g, 3, (int32_t)slot);
        lwz(g, 4, (int32_t)(indexSlot + lowHalf(index)));
        if (size != 1)
        {
            constant(g, 0, (int32_t)size);
            put(g, iX(4, 4, 0, 235));
        }
        put(g, subtract ? iX(3, 4, 3, 40) : iX(3, 3, 4, 266));
        stw(g, 3, (int32_t)slot);
    }

    void subtractPointers(G& g) const { put(g, iX(3, 3, 4, 40)); }

    bool returnsByAddress(Type* t) const { return t->kind == kValue && valueSize(t) > 8; }
    uint32_t thisRegister(bool hiddenRet) const { return hiddenRet ? 4 : 3; }

    void enterFrame(G& g, uint32_t frameSize) const
    {
        put(g, iD(opStwu, 1, 1, -(int32_t)frameSize));
        put(g, kMflr0);
        stw(g, 0, (int32_t)frameSize + 4);
    }

    void saveRegisters(G& g) const
    {
        for (uint32_t f = 14; f <= 31; ++f)
            put(g, iD(opStfd, f, 1, (int32_t)(g.nvBase + (f - 14) * 8)));
        put(g, iD(opStmw, 14, 1, (int32_t)(g.nvBase + 144)));
        put(g, iX(0, 0, 0, 19));
        stw(g, 0, (int32_t)(g.nvBase + 216));
    }

    void restoreRegisters(G& g) const
    {
        lwz(g, 0, (int32_t)(g.nvBase + 216));
        put(g, (31u << 26) | (0u << 21) | (0xFFu << 12) | (144u << 1));
        put(g, iD(opLmw, 14, 1, (int32_t)(g.nvBase + 144)));
        for (uint32_t f = 14; f <= 31; ++f)
            put(g, iD(opLfd, f, 1, (int32_t)(g.nvBase + (f - 14) * 8)));
    }

    void leaveFrame(G& g) const
    {
        lwz(g, 0, (int32_t)g.frameSize + 4);
        put(g, kMtlr0);
        addImm(g, 1, 1, (int32_t)g.frameSize);
        put(g, kBlr);
    }

    void spillArgs(G& g, bool widen) const
    {
        uint32_t save = temp(g, argSave);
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
                    storePair(g, home);
                    break;
                case skR4:
                case skR8:
                    if (fr <= 8)
                        put(g, iD(opLfd, 1, 1, (int32_t)(save + 32 + (fr++ - 1) * 8)));
                    else
                    {
                        if (s.k == skR8)
                            stackAt = (stackAt + 7) & ~7u;
                        put(g, iD(s.k == skR4 ? opLfs : opLfd, 1, 1, (int32_t)(g.frameSize + stackAt)));
                        stackAt += s.k == skR4 ? 4 : 8;
                    }
                    storeFloat(g, s.k, 1, home);
                    break;
                default:
                {
                    uint32_t reg = s.k == skVal ? 11 : 0;
                    if (gr <= 10)
                        lwz(g, reg, (int32_t)(save + (gr++ - 3) * 4));
                    else
                    {
                        lwz(g, reg, (int32_t)(g.frameSize + stackAt));
                        stackAt += 4;
                    }
                    if (s.k == skVal)
                        copyMem(g, 1, (int32_t)home, 11, 0, valueSize(t));
                    else
                        storeSmall(g, widen || t->kind != kPrim ? 4 : primSize(t->prim), 0, (int32_t)home, 1);
                    break;
                }
            }
        }
    }

    void marshal(G& g, ArgSrc* src, uint32_t count, bool hiddenRet, uint32_t retTemp) const
    {
        uint32_t gr = 3, fr = 1, stackAt = 8;
        if (hiddenRet)
        {
            addImm(g, 3, 1, (int32_t)retTemp);
            gr = 4;
        }
        for (uint32_t i = 0; i < count; ++i)
        {
            SType want = src[i].declared ? stOf(src[i].declared) : src[i].s;
            SType have = src[i].s;
            uint32_t off = src[i].off;
            switch (want.k)
            {
                case skI8:
                    if ((gr - 3) & 1)
                        ++gr;
                    if (gr <= 9)
                    {
                        loadPair(g, have, off, gr, gr + 1);
                        gr += 2;
                        break;
                    }
                    gr = 11;
                    stackAt = (stackAt + 7) & ~7u;
                    if (have.k == skI8)
                    {
                        lwz(g, 0, (int32_t)off);
                        stw(g, 0, (int32_t)stackAt);
                        lwz(g, 0, (int32_t)off + 4);
                        stw(g, 0, (int32_t)stackAt + 4);
                    }
                    else
                    {
                        lwz(g, 0, (int32_t)off);
                        stw(g, 0, (int32_t)stackAt + 4);
                        put(g, signWord(0, 0));
                        stw(g, 0, (int32_t)stackAt);
                    }
                    stackAt += 8;
                    break;
                case skR4:
                case skR8:
                    if (fr <= 8)
                    {
                        loadFloat(g, have.k, off, fr++, want.k);
                        break;
                    }
                    loadFloat(g, have.k, off, 13, want.k);
                    if (want.k == skR8)
                        stackAt = (stackAt + 7) & ~7u;
                    storeFloat(g, want.k, 13, stackAt);
                    stackAt += want.k == skR4 ? 4 : 8;
                    break;
                default:
                {
                    uint32_t r = gr <= 10 ? gr : 0;
                    if (want.k == skVal)
                    {
                        if (have.k != skVal)
                            fail("value type argument from a non-value in", g.m->key);
                        addImm(g, r, 1, (int32_t)off);
                    }
                    else
                    {
                        lwz(g, r, (int32_t)(off + lowHalf(have.k)));
                        if (src[i].declared)
                            narrowReg(g, src[i].declared, r);
                    }
                    if (gr <= 10)
                    {
                        ++gr;
                        break;
                    }
                    stw(g, 0, (int32_t)stackAt);
                    stackAt += 4;
                    break;
                }
            }
        }
        if (stackAt > 8 && stackAt - 8 > g.outArea)
            g.outArea = stackAt - 8;
    }

    void storeResult(G& g, Type* ret, uint32_t dst) const
    {
        SType s = stOf(ret);
        switch (s.k)
        {
            case skI8: storePair(g, dst); return;
            case skR4: case skR8: storeFloat(g, s.k, 1, dst); return;
            case skVal:
            {
                uint32_t size = valueSize(ret);
                storePair(g, g.scratch);
                copyMem(g, 1, (int32_t)dst, 1, (int32_t)(g.scratch + (size <= 4 ? 4 : 8) - size), size);
                return;
            }
            default:
                narrowReg(g, ret, 3);
                stw(g, 3, (int32_t)dst);
                return;
        }
    }

    void loadReturn(G& g, SType v, uint32_t src) const
    {
        SType s = stOf(g.retType);
        switch (s.k)
        {
            case skI8: loadPair(g, v, src, 3, 4); return;
            case skR4: case skR8: loadFloat(g, v.k, src, 1, s.k); return;
            case skVal:
            {
                uint32_t size = valueSize(g.retType);
                uint32_t t = g.scratch;
                constant(g, 0, 0);
                stw(g, 0, (int32_t)t);
                stw(g, 0, (int32_t)t + 4);
                copyMem(g, 1, (int32_t)(t + (size <= 4 ? 4 : 8) - size), 1, (int32_t)src, size);
                lwz(g, 3, (int32_t)t);
                lwz(g, 4, (int32_t)t + 4);
                return;
            }
            default:
                lwz(g, 3, (int32_t)(src + lowHalf(v.k)));
                narrowReg(g, g.retType, 3);
                return;
        }
    }

    void saveResult(G& g, Type* ret, uint32_t at) const
    {
        SK k = stOf(ret).k;
        if (k == skR4 || k == skR8)
            storeFloat(g, skR8, 1, at);
        else
            storePair(g, at);
    }

    void restoreResult(G& g, Type* ret, uint32_t at) const
    {
        SK k = stOf(ret).k;
        if (k == skR4 || k == skR8)
        {
            put(g, iD(opLfd, 1, 1, (int32_t)at));
            return;
        }
        lwz(g, 3, (int32_t)at);
        lwz(g, 4, (int32_t)at + 4);
    }

    void enterTry(G& g, uint32_t frame, int32_t body) const
    {
        uint32_t tryTop = g.c->rt.tryTop;
        threadBase(g, 11);
        addImm(g, 12, 1, (int32_t)frame);
        lwz(g, 0, (int32_t)tryTop, 11);
        stw(g, 0, 0, 12);
        stw(g, 12, (int32_t)tryTop, 11);
        stw(g, 31, (int32_t)frame + 4);
        put(g, 0x48000005u);
        put(g, 0x7D8802A6u);
        uint32_t base = g.words.count - 1;
        uint32_t receiverAt = g.words.count;
        put(g, iD(opAddi, 12, 12, 0));
        stw(g, 12, (int32_t)frame + 8);
        lwz(g, 0, 0);
        stw(g, 0, (int32_t)frame + 12);
        stw(g, 1, (int32_t)frame + 16);
        branch(g, body);
        g.words[receiverAt] = iD(opAddi, 12, 12, (int32_t)((g.words.count - base) * 4));
    }

    void thunk(Compiler& c, bool hiddenRet, uint32_t addr, Method* m) const
    {
        uint32_t r = thisRegister(hiddenRet);
        c.out.code.push(iD(opAddi, r, r, kBoxData));
        c.out.codeFix.push(Fix{c.out.code.count * 4, fxCall, addr, m});
        c.out.code.push(jumpWord());
    }

private:
    void negatePair(G& g) const
    {
        put(g, iD(opSubfic, 4, 4, 0));
        put(g, iX(3, 3, 0, 200));
    }

    void intToDouble(G& g, uint32_t reg, bool isUnsigned, uint32_t f) const
    {
        uint32_t t = temp(g, 8);
        put(g, iD(opAddis, 0, 0, 0x4330));
        stw(g, 0, (int32_t)t);
        if (!isUnsigned)
            put(g, iD(opXoris, reg, reg, 0x8000));
        stw(g, reg, (int32_t)t + 4);
        put(g, iD(opLfd, f, 1, (int32_t)t));
        address(g, 12, g.c->doubleConst(isUnsigned ? 0x4330000000000000ull : 0x4330000080000000ull), 0);
        put(g, iD(opLfd, 13, 12, 0));
        put(g, iF(63, f, f, 13, 0, 20));
    }

    void atMost(G& g, int32_t limit) const
    {
        put(g, iD(opCmpli, 0, 3, limit));
        overflowIf(g, cGtU);
    }

    void checkRange(G& g, Prim to, bool srcUnsigned) const
    {
        switch (to)
        {
            case pI1:
            case pI2:
                if (srcUnsigned)
                {
                    atMost(g, to == pI1 ? 0x7F : 0x7FFF);
                    return;
                }
                put(g, iX(3, 4, 0, to == pI1 ? 954 : 922));
                compareInts(g, 3, 4, false);
                overflowIf(g, cNe);
                return;
            case pU1: atMost(g, 0xFF); return;
            case pU2: atMost(g, 0xFFFF); return;
            case pI4: case pI: case pU4: case pU:
                if (srcUnsigned == (to == pI4 || to == pI))
                {
                    compareConstant(g, 3, 0);
                    overflowIf(g, cLt);
                }
                return;
            default: return;
        }
    }
};

}

const Target& wiiuTarget()
{
    static constexpr PowerPc instance;
    return instance;
}

}
