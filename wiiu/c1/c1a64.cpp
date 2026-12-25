#include "c1target.h"

namespace c1
{

namespace
{

const uint32_t kZero = 31;
const uint32_t kSp = 31;
const uint32_t kScratch = 17;
const uint32_t kFramePointer = 29;
const uint32_t kLink = 30;
const uint32_t kResultAddress = 8;
const uint32_t kWide = 1u << 31;
const uint32_t kNop = 0xD503201Fu;
const uint32_t kRet = 0xD65F03C0u;
const uint32_t kTrap = 0xD4200020u;
const uint32_t kThrowOverflow = 4;

enum RawCond
{
    rcEq = 0, rcNe = 1, rcHs = 2, rcLo = 3, rcMi = 4, rcPl = 5, rcVs = 6, rcHi = 8, rcLs = 9, rcGe = 10, rcLt = 11, rcGt = 12, rcLe = 13
};

struct FloatStruct
{
    Prim kind;
    uint32_t count;
};

uint32_t x(uint32_t r)
{
    if (r >= rArg0 && r <= rArg0 + 7)
        return r - rArg0;
    switch (r)
    {
        case rTemp: return 12;
        case rFrame: return kSp;
        case rBase: return 9;
        case rCall: return 10;
        default: fail("register has no Switch 2 counterpart");
    }
}

uint32_t rrr(uint32_t op, uint32_t d, uint32_t n, uint32_t m)
{
    return op | (m << 16) | (n << 5) | d;
}

uint32_t logShifted(uint32_t bits)
{
    uint32_t n = 0;
    while ((1u << n) < bits)
        ++n;
    return n;
}

RawCond raw(Cond c)
{
    switch (c)
    {
        case cEq: case cFEq: return rcEq;
        case cNe: case cFNotEq: return rcNe;
        case cLt: case cFLtOrUn: return rcLt;
        case cGe: case cFGe: return rcGe;
        case cGt: case cFGt: return rcGt;
        case cLe: case cFNotGt: return rcLe;
        case cLtU: return rcLo;
        case cGeU: return rcHs;
        case cGtU: case cFGtOrUn: return rcHi;
        case cLeU: case cFLe: return rcLs;
        case cFLt: return rcMi;
        case cFNotLt: return rcPl;
    }
    fail("condition not available on Switch 2");
}

void addConstant(G& g, uint32_t d, uint32_t n, int32_t value)
{
    if (!value && d == n)
        return;
    uint32_t op = value < 0 ? 0xD1000000u : 0x91000000u;
    uint32_t amount = value < 0 ? 0u - (uint32_t)value : (uint32_t)value;
    if (amount >= (1u << 24))
        fail("stack frame too large to address");
    if (amount >> 12)
    {
        put(g, op | (1u << 22) | ((amount >> 12) << 10) | (n << 5) | d);
        n = d;
    }
    if ((amount & 0xFFF) || !(amount >> 12))
        put(g, op | ((amount & 0xFFF) << 10) | (n << 5) | d);
}

void memory(G& g, uint32_t op, uint32_t bytes, uint32_t reg, uint32_t base, int32_t off)
{
    if (off >= 0 && !((uint32_t)off % bytes) && (uint32_t)off / bytes < 4096)
    {
        put(g, op | (1u << 24) | (((uint32_t)off / bytes) << 10) | (base << 5) | reg);
        return;
    }
    if (off >= -256 && off < 256)
    {
        put(g, op | (((uint32_t)off & 0x1FF) << 12) | (base << 5) | reg);
        return;
    }
    addConstant(g, kScratch, base, off);
    put(g, op | (1u << 24) | (kScratch << 5) | reg);
}

void ldrX(G& g, uint32_t reg, int32_t off, uint32_t base = kSp) { memory(g, 0xF8400000u, 8, reg, base, off); }
void strX(G& g, uint32_t reg, int32_t off, uint32_t base = kSp) { memory(g, 0xF8000000u, 8, reg, base, off); }
void ldrW(G& g, uint32_t reg, int32_t off, uint32_t base = kSp) { memory(g, 0xB8400000u, 4, reg, base, off); }
void strW(G& g, uint32_t reg, int32_t off, uint32_t base = kSp) { memory(g, 0xB8000000u, 4, reg, base, off); }

void loadV(G& g, bool wide, uint32_t v, int32_t off, uint32_t base = kSp)
{
    memory(g, wide ? 0xFC400000u : 0xBC400000u, wide ? 8 : 4, v, base, off);
}

void storeV(G& g, bool wide, uint32_t v, int32_t off, uint32_t base = kSp)
{
    memory(g, wide ? 0xFC000000u : 0xBC000000u, wide ? 8 : 4, v, base, off);
}

void loadLong(G& g, uint32_t reg, SK from, uint32_t off)
{
    if (from == skI4)
        memory(g, 0xB8800000u, 4, reg, kSp, (int32_t)off);
    else
        ldrX(g, reg, (int32_t)off);
}

void moveX(G& g, uint32_t d, uint32_t n)
{
    if (d != n)
        put(g, rrr(0xAA0003E0u, d, 0, n));
}

void constantW(G& g, uint32_t reg, uint32_t value)
{
    if (value <= 0xFFFF)
    {
        put(g, 0x52800000u | (value << 5) | reg);
        return;
    }
    if (~value <= 0xFFFF)
    {
        put(g, 0x12800000u | (~value << 5) | reg);
        return;
    }
    put(g, 0x52800000u | ((value & 0xFFFF) << 5) | reg);
    put(g, 0x72A00000u | ((value >> 16) << 5) | reg);
}

void compareX(G& g, uint32_t n, uint32_t m) { put(g, rrr(0xEB000000u, kZero, n, m)); }
void compareW(G& g, uint32_t n, uint32_t m) { put(g, rrr(0x6B000000u, kZero, n, m)); }
void compareZeroX(G& g, uint32_t n) { put(g, 0xF1000000u | (n << 5) | kZero); }

void skipWhen(G& g, uint32_t c, uint32_t words)
{
    put(g, 0x54000000u | ((words + 1) << 5) | c);
}

void overflowWhen(G& g, RawCond c)
{
    skipWhen(g, c ^ 1, 2);
    constantW(g, 0, kThrowOverflow);
    callAbs(g, g.c->rt.throwKind);
}

uint32_t signExtend(uint32_t bits, uint32_t d, uint32_t n) { return 0x93400000u | ((bits - 1) << 10) | (n << 5) | d; }
uint32_t zeroExtend(uint32_t bits, uint32_t d, uint32_t n) { return 0xD3400000u | ((bits - 1) << 10) | (n << 5) | d; }

bool collectFloats(Type* t, FloatStruct& f)
{
    if (t->kind == kPrim)
    {
        if ((t->prim != pR4 && t->prim != pR8) || (f.count && f.kind != t->prim))
            return false;
        f.kind = t->prim;
        return ++f.count <= 4;
    }
    if (t->kind != kValue)
        return false;
    requireLayout(t);
    for (uint32_t i = 0; i < t->fields.count; ++i)
    {
        Field* field = t->fields[i];
        if (field->isStatic)
            continue;
        for (uint32_t k = 0; k < (field->inlineLength > 1 ? field->inlineLength : 1); ++k)
            if (!collectFloats(field->type, f))
                return false;
    }
    return true;
}

bool floatStruct(Type* t, FloatStruct& f)
{
    f = FloatStruct{pNone, 0};
    return t->kind == kValue && collectFloats(t, f) && f.count && valueSize(t) == f.count * primSize(f.kind);
}

struct ArgumentPlace
{
    enum Kind : uint8_t { integer, vector, stack } kind;
    uint32_t index;
};

class Arguments
{
public:
    ArgumentPlace integers(uint32_t count) { return take(_integers, count, count * 8, ArgumentPlace::integer); }
    ArgumentPlace vectors(uint32_t count, uint32_t bytes) { return take(_vectors, count, bytes, ArgumentPlace::vector); }
    uint32_t stackSize() const { return _stack; }

private:
    ArgumentPlace take(uint32_t& used, uint32_t count, uint32_t bytes, ArgumentPlace::Kind kind)
    {
        if (used + count <= 8)
        {
            used += count;
            return ArgumentPlace{kind, used - count};
        }
        used = 8;
        uint32_t at = _stack;
        _stack += (bytes + 7) & ~7u;
        return ArgumentPlace{ArgumentPlace::stack, at};
    }

    uint32_t _integers = 0;
    uint32_t _vectors = 0;
    uint32_t _stack = 0;
};

class Arm64 : public Target
{
public:
    constexpr Arm64()
    {
        name = "Switch 2";
        pointerSize = 8;
        arrayLength = 8;
        arrayData = 16;
        tryFrameSize = 48;
        outStart = 0;
        frameSave = 16;
        ehSave = 144;
        resultSize = 32;
        argSave = 64;
        jumpRange = 0x8000000;
        farJumpWords = 0;
        bigEndian = false;
        rt = RtLayout{0, 8, 16, 24, 32, 36, 40, 48, 56, 64, 72, 80, 88, 96};
    }

    uint32_t jumpWord() const { return 0x14000000u; }

    uint32_t patchJump(uint32_t word, int32_t bytes) const
    {
        return (word & 0xFC000000u) | (((uint32_t)bytes >> 2) & 0x03FFFFFFu);
    }

    uint32_t link(uint32_t word, LinkKind kind, uint32_t here, uint32_t to) const
    {
        switch (kind)
        {
            case fxCall: return patchJump(word, (int32_t)(to - here));
            case fxAddrHigh:
            {
                uint32_t pages = (uint32_t)((int32_t)((to & ~0xFFFu) - (here & ~0xFFFu)) >> 12);
                return word | ((pages & 3) << 29) | (((pages >> 2) & 0x7FFFF) << 5);
            }
            default: return word | ((to & 0xFFF) << 10);
        }
    }

    uint32_t emptyWord() const { return kNop; }
    void farJump(Compiler&, uint32_t, uint32_t, Method*) const { fail("far jumps are not used on Switch 2"); }
    void skipIf(G& g, Cond c, bool whenTrue, uint32_t words) const { skipWhen(g, whenTrue ? raw(c) : raw(c) ^ 1, words); }

    void call(G& g, uint32_t addr, Method* m) const
    {
        g.fixes.push(Fix{g.words.count * 4, fxCall, addr, m});
        put(g, 0x94000000u);
    }

    void callRegister(G& g, uint32_t reg) const { put(g, 0xD63F0000u | (x(reg) << 5)); }
    void callVariadic(G& g, uint32_t addr) const { call(g, addr, 0); }
    void trap(G& g) const { put(g, kTrap); }
    void constant(G& g, uint32_t reg, int32_t value) const { constantW(g, x(reg), (uint32_t)value); }

    void address(G& g, uint32_t reg, uint32_t addr, Method* m) const
    {
        g.fixes.push(Fix{g.words.count * 4, fxAddrHigh, addr, m});
        put(g, 0x90000000u | x(reg));
        g.fixes.push(Fix{g.words.count * 4, fxAddrLow, addr, m});
        put(g, 0x91000000u | (x(reg) << 5) | x(reg));
    }

    void addImm(G& g, uint32_t rt, uint32_t ra, int32_t value) const { addConstant(g, x(rt), x(ra), value); }
    void move(G& g, uint32_t to, uint32_t from) const { moveX(g, x(to), x(from)); }

    void threadBase(G& g, uint32_t reg) const
    {
        put(g, 0x910003E0u | x(reg));
        put(g, 0x926CAC00u | (x(reg) << 5) | x(reg));
    }

    void fence(G& g, Fence kind) const
    {
        put(g, kind == fnLoad ? 0xD50339BFu : kind == fnPublish ? 0xD5033ABFu : 0xD5033BBFu);
    }

    void loadInt(G& g, uint32_t reg, int32_t off, uint32_t base) const { ldrW(g, x(reg), off, x(base)); }
    void storeInt(G& g, uint32_t reg, int32_t off, uint32_t base) const { strW(g, x(reg), off, x(base)); }
    void loadPointer(G& g, uint32_t reg, int32_t off, uint32_t base) const { ldrX(g, x(reg), off, x(base)); }
    void storePointer(G& g, uint32_t reg, int32_t off, uint32_t base) const { strX(g, x(reg), off, x(base)); }
    void loadState(G& g, uint32_t reg, uint32_t base) const { put(g, 0x08DFFC00u | (x(base) << 5) | x(reg)); }
    void loadByte(G& g, uint32_t reg, int32_t off, uint32_t base) const { memory(g, 0x38400000u, 1, x(reg), x(base), off); }

    void storeSmall(G& g, uint32_t size, uint32_t reg, int32_t off, uint32_t base) const
    {
        memory(g, size == 1 ? 0x38000000u : size == 2 ? 0x78000000u : 0xB8000000u, size, x(reg), x(base), off);
    }

    void storeLongConstant(G& g, uint32_t dst, uint64_t bits) const
    {
        put(g, 0xD2800000u | ((uint32_t)(bits & 0xFFFF) << 5));
        for (uint32_t part = 1; part < 4; ++part)
        {
            uint32_t half = (uint32_t)(bits >> (part * 16)) & 0xFFFF;
            if (half)
                put(g, 0xF2800000u | (part << 21) | (half << 5));
        }
        strX(g, 0, (int32_t)dst);
    }

    void loadPrimitive(G& g, Type* t, uint32_t base, int32_t off, uint32_t dst) const
    {
        uint32_t from = x(base);
        switch (t->kind == kPrim ? t->prim : pI)
        {
            case pBool: case pU1: memory(g, 0x38400000u, 1, 0, from, off); break;
            case pI1: memory(g, 0x38C00000u, 1, 0, from, off); break;
            case pChar: case pU2: memory(g, 0x78400000u, 2, 0, from, off); break;
            case pI2: memory(g, 0x78C00000u, 2, 0, from, off); break;
            case pI4: case pU4: case pR4: ldrW(g, 0, off, from); break;
            default:
                ldrX(g, 0, off, from);
                strX(g, 0, (int32_t)dst);
                return;
        }
        strW(g, 0, (int32_t)dst);
    }

    void storePrimitive(G& g, Type* t, SK from, uint32_t src, uint32_t base, int32_t off) const
    {
        Prim p = t->kind == kPrim ? t->prim : pI;
        if (p == pR4 || p == pR8)
        {
            loadFloat(g, from, src, 1, p == pR4 ? skR4 : skR8);
            storeV(g, p == pR8, 0, off, x(base));
            return;
        }
        if (primSize(p) == 8)
        {
            loadLong(g, 0, from, src);
            strX(g, 0, off, x(base));
            return;
        }
        ldrW(g, 0, (int32_t)src);
        storeSmall(g, primSize(p), rArg0, off, base);
    }

    void loadFloat(G& g, SK from, uint32_t src, uint32_t f, SK as) const
    {
        if (from != skR4 && from != skR8)
            fail("float operation on a non-float value in", g.m->key);
        uint32_t v = f - 1;
        loadV(g, from == skR8, v, (int32_t)src);
        if (from == skR4 && as == skR8)
            put(g, 0x1E22C000u | (v << 5) | v);
        else if (from == skR8 && as == skR4)
            put(g, 0x1E624000u | (v << 5) | v);
    }

    void storeFloat(G& g, SK as, uint32_t f, uint32_t dst) const { storeV(g, as == skR8, f - 1, (int32_t)dst); }

    void copySmall(G& g, uint32_t dstReg, int32_t dstOff, uint32_t srcReg, int32_t srcOff, uint32_t size) const
    {
        uint32_t at = 0;
        for (uint32_t bytes = 8; bytes; bytes /= 2)
            for (; at + bytes <= size; at += bytes)
            {
                uint32_t op = logShifted(bytes) << 30 | 0x38000000u;
                memory(g, op | 0x00400000u, bytes, x(rTemp), x(srcReg), srcOff + (int32_t)at);
                memory(g, op, bytes, x(rTemp), x(dstReg), dstOff + (int32_t)at);
            }
    }

    void zeroSmall(G& g, uint32_t dstReg, int32_t dstOff, uint32_t size) const
    {
        uint32_t at = 0;
        for (uint32_t bytes = 8; bytes; bytes /= 2)
            for (; at + bytes <= size; at += bytes)
                memory(g, logShifted(bytes) << 30 | 0x38000000u, bytes, kZero, x(dstReg), dstOff + (int32_t)at);
    }

    void cardMark(G& g, uint32_t reg) const
    {
        address(g, rCall, g.c->rt.cardTable, 0);
        ldrX(g, x(rCall), 0, x(rCall));
        put(g, 0xD349FC00u | (x(reg) << 5) | x(rTemp));
        constantW(g, kScratch, 1);
        put(g, rrr(0x38206800u, kScratch, x(rCall), x(rTemp)));
    }

    void narrow(G& g, Prim p, uint32_t reg) const
    {
        uint32_t r = x(reg);
        switch (p)
        {
            case pBool: case pU1: put(g, 0x53001C00u | (r << 5) | r); return;
            case pI1: put(g, 0x13001C00u | (r << 5) | r); return;
            case pChar: case pU2: put(g, 0x53003C00u | (r << 5) | r); return;
            case pI2: put(g, 0x13003C00u | (r << 5) | r); return;
            default: return;
        }
    }

    void compareConstant(G& g, uint32_t reg, int32_t value) const
    {
        if (value >= 0 && value < 4096)
        {
            put(g, 0x71000000u | ((uint32_t)value << 10) | (x(reg) << 5) | kZero);
            return;
        }
        constantW(g, kScratch, (uint32_t)value);
        compareW(g, x(reg), kScratch);
    }

    void compareNull(G& g, uint32_t reg) const { compareZeroX(g, x(reg)); }
    void compareInts(G& g, uint32_t a, uint32_t b, bool) const { compareW(g, x(a), x(b)); }
    void comparePointers(G& g, uint32_t a, uint32_t b) const { compareX(g, x(a), x(b)); }

    void compareLongs(G& g, const SType& a, uint32_t sa, const SType& b, uint32_t sb, bool) const
    {
        loadLong(g, 0, a.k, sa);
        loadLong(g, 1, b.k, sb);
        compareX(g, 0, 1);
    }

    Cond compareFloats(G& g, const SType& a, uint32_t sa, const SType& b, uint32_t sb, Cond c, bool unordered) const
    {
        loadFloat(g, a.k, sa, 1, skR8);
        loadFloat(g, b.k, sb, 2, skR8);
        put(g, 0x1E602000u | (1u << 16));
        switch (c)
        {
            case cNe: return cFNotEq;
            case cLt: return unordered ? cFLtOrUn : cFLt;
            case cGt: return unordered ? cFGtOrUn : cFGt;
            case cGe: return unordered ? cFNotLt : cFGe;
            case cLe: return unordered ? cFNotGt : cFLe;
            default: return cFEq;
        }
    }

    void testLong(G& g, uint32_t src) const
    {
        ldrX(g, 0, (int32_t)src);
        compareZeroX(g, 0);
    }

    void boolResult(G& g, Cond c, uint32_t dst) const
    {
        put(g, 0x1A9F07E0u | ((uint32_t)(raw(c) ^ 1) << 12));
        strW(g, 0, (int32_t)dst);
    }

    void arithFloat(G& g, uint32_t op, SK k, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const
    {
        loadFloat(g, a.k, sa, 1, k);
        loadFloat(g, b.k, sb, 2, k);
        uint32_t size = k == skR8 ? 1u << 22 : 0;
        switch (op)
        {
            case 0x58: put(g, rrr(0x1E202800u | size, 0, 0, 1)); break;
            case 0x59: put(g, rrr(0x1E203800u | size, 0, 0, 1)); break;
            case 0x5A: put(g, rrr(0x1E200800u | size, 0, 0, 1)); break;
            case 0x5B: put(g, rrr(0x1E201800u | size, 0, 0, 1)); break;
            case 0x5D: call(g, k == skR4 ? g.c->rt.fmodf : g.c->rt.fmod, 0); break;
            default: failf("unsupported float operator", op);
        }
        storeFloat(g, k, 1, sa);
    }

    void arithLong(G& g, uint32_t op, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const
    {
        const Runtime& r = g.c->rt;
        loadLong(g, 0, a.k, sa);
        loadLong(g, 1, b.k, sb);
        integerOp(g, op, kWide, r.divI8, r.divU8, r.remI8, r.remU8);
        strX(g, 0, (int32_t)sa);
    }

    void arithInt(G& g, uint32_t op, uint32_t sa, uint32_t sb) const
    {
        const Runtime& r = g.c->rt;
        ldrW(g, 0, (int32_t)sa);
        ldrW(g, 1, (int32_t)sb);
        integerOp(g, op, 0, r.divI4, r.divU4, r.remI4, r.remU4);
        strW(g, 0, (int32_t)sa);
    }

    void checkedLong(G& g, uint32_t op, const SType& a, uint32_t sa, const SType& b, uint32_t sb) const
    {
        const Runtime& r = g.c->rt;
        uint32_t helpers[] = {r.addOvfI8, r.addOvfU8, r.mulOvfI8, r.mulOvfU8, r.subOvfI8, r.subOvfU8};
        loadLong(g, 0, a.k, sa);
        loadLong(g, 1, b.k, sb);
        call(g, helpers[op - 0xD6], 0);
        strX(g, 0, (int32_t)sa);
    }

    void checkedInt(G& g, uint32_t op, uint32_t sa, uint32_t sb) const
    {
        ldrW(g, 0, (int32_t)sa);
        ldrW(g, 1, (int32_t)sb);
        switch (op)
        {
            case 0xD6: put(g, rrr(0x2B000000u, 0, 0, 1)); overflowWhen(g, rcVs); break;
            case 0xD7: put(g, rrr(0x2B000000u, 0, 0, 1)); overflowWhen(g, rcHs); break;
            case 0xD8:
                put(g, rrr(0x9B207C00u, 0, 0, 1));
                put(g, signExtend(32, 1, 0));
                compareX(g, 0, 1);
                overflowWhen(g, rcNe);
                break;
            case 0xD9:
                put(g, rrr(0x9BA07C00u, 0, 0, 1));
                put(g, zeroExtend(32, 1, 0));
                compareX(g, 0, 1);
                overflowWhen(g, rcNe);
                break;
            case 0xDA: put(g, rrr(0x6B000000u, 0, 0, 1)); overflowWhen(g, rcVs); break;
            default: put(g, rrr(0x6B000000u, 0, 0, 1)); overflowWhen(g, rcLo); break;
        }
        strW(g, 0, (int32_t)sa);
    }

    void unary(G& g, uint32_t op, SK k, uint32_t slot) const
    {
        if (k == skR4 || k == skR8)
        {
            loadFloat(g, k, slot, 1, k);
            put(g, 0x1E214000u | (k == skR8 ? 1u << 22 : 0));
            storeFloat(g, k, 1, slot);
            return;
        }
        uint32_t inverted = op == 0x65 ? rrr(0x4B000000u, 0, kZero, 0) : rrr(0x2A200000u, 0, kZero, 0);
        if (isLong(k))
        {
            ldrX(g, 0, (int32_t)slot);
            put(g, inverted | kWide);
            strX(g, 0, (int32_t)slot);
            return;
        }
        ldrW(g, 0, (int32_t)slot);
        put(g, inverted);
        strW(g, 0, (int32_t)slot);
    }

    void absolute(G& g, SK k, uint32_t slot) const
    {
        if (k == skR4 || k == skR8)
        {
            loadFloat(g, k, slot, 1, k);
            put(g, 0x1E20C000u | (k == skR8 ? 1u << 22 : 0));
            storeFloat(g, k, 1, slot);
            return;
        }
        uint32_t size = isLong(k) ? kWide : 0;
        isLong(k) ? ldrX(g, 0, (int32_t)slot) : ldrW(g, 0, (int32_t)slot);
        put(g, 0x71000000u | size | kZero);
        put(g, rrr(0x5A800400u, 0, 0, 0) | size | (rcGe << 12));
        put(g, 0x71000000u | size | kZero);
        overflowWhen(g, rcLt);
        isLong(k) ? strX(g, 0, (int32_t)slot) : strW(g, 0, (int32_t)slot);
    }

    void toFloat(G& g, Prim to, bool srcUnsigned, const SType& a, uint32_t slot) const
    {
        SK as = to == pR4 ? skR4 : skR8;
        if (a.k == skR4 || a.k == skR8)
            loadFloat(g, a.k, slot, 1, as);
        else
        {
            bool wide = isLong(a.k);
            wide ? ldrX(g, 0, (int32_t)slot) : ldrW(g, 0, (int32_t)slot);
            put(g, (srcUnsigned ? 0x1E230000u : 0x1E220000u) | (wide ? kWide : 0) | (as == skR8 ? 1u << 22 : 0));
        }
        storeFloat(g, as, 1, slot);
    }

    void toLong(G& g, uint32_t op, Prim to, bool checked, bool srcUnsigned, const SType& a, uint32_t slot) const
    {
        const Runtime& r = g.c->rt;
        if (a.k == skR4 || a.k == skR8)
        {
            loadFloat(g, a.k, slot, 1, skR8);
            if (checked)
                call(g, to == pI8 ? r.d2i8Ovf : r.d2u8Ovf, 0);
            else
                put(g, (to == pI8 ? 0x1E780000u : 0x1E790000u) | kWide);
        }
        else if (isLong(a.k))
        {
            ldrX(g, 0, (int32_t)slot);
            if (checked && srcUnsigned == (to == pI8))
            {
                compareZeroX(g, 0);
                overflowWhen(g, rcLt);
            }
        }
        else if (srcUnsigned || (to == pU8 && !checked))
            ldrW(g, 0, (int32_t)slot);
        else
        {
            loadLong(g, 0, skI4, slot);
            if (to == pU8)
            {
                compareZeroX(g, 0);
                overflowWhen(g, rcLt);
            }
        }
        (void)op;
        strX(g, 0, (int32_t)slot);
    }

    void toInt(G& g, Prim to, bool checked, bool srcUnsigned, const SType& a, uint32_t slot) const
    {
        bool fromFloat = a.k == skR4 || a.k == skR8;
        if (fromFloat)
            loadFloat(g, a.k, slot, 1, skR8);
        if (!checked)
        {
            if (fromFloat)
                put(g, to == pU4 ? 0x1E790000u : 0x1E780000u);
            else
                ldrW(g, 0, (int32_t)slot);
            narrow(g, to, rArg0);
            strW(g, 0, (int32_t)slot);
            return;
        }
        if (fromFloat)
        {
            call(g, g.c->rt.d2i8Ovf, 0);
            srcUnsigned = false;
        }
        else if (srcUnsigned && !isLong(a.k))
            ldrW(g, 0, (int32_t)slot);
        else
            loadLong(g, 0, a.k, slot);
        if (srcUnsigned)
        {
            compareZeroX(g, 0);
            overflowWhen(g, rcLt);
        }
        uint32_t bits = primSize(to) * 8;
        bool isSigned = to == pI1 || to == pI2 || to == pI4;
        put(g, isSigned ? signExtend(bits, 1, 0) : zeroExtend(bits, 1, 0));
        compareX(g, 0, 1);
        overflowWhen(g, rcNe);
        strW(g, 0, (int32_t)slot);
    }

    void hashPrimitive(G& g, Prim p, uint32_t src, uint32_t dst) const
    {
        if (primSize(p) == 8)
        {
            ldrX(g, 0, (int32_t)src);
            put(g, rrr(0xCA400000u, 0, 0, 0) | (32u << 10));
        }
        else
        {
            ldrW(g, 0, (int32_t)src);
            if (p == pChar)
                put(g, rrr(0x2A000000u, 0, 0, 0) | (16u << 10));
        }
        strW(g, 0, (int32_t)dst);
    }

    void swapBytes(G&, Prim, uint32_t) const { fail("byte swapping is not used on Switch 2"); }

    void elementAddress(G& g, uint32_t size) const
    {
        uint32_t base = x(rBase), index = x(rArg1);
        if (size & (size - 1))
        {
            constantW(g, x(rTemp), size);
            put(g, rrr(0x9B000000u, base, index, x(rTemp)) | (base << 10));
        }
        else
            put(g, rrr(0x8B000000u, base, base, index) | (logShifted(size) << 10));
        addConstant(g, base, base, (int32_t)arrayData);
    }

    void loadChar(G& g, uint32_t chars) const
    {
        uint32_t base = x(rBase);
        put(g, rrr(0x8B000000u, base, base, x(rArg1)) | (1u << 10));
        memory(g, 0x78400000u, 2, 0, base, (int32_t)chars);
    }

    void scalePointer(G& g, uint32_t size, SK index, uint32_t slot, uint32_t indexSlot, bool subtract) const
    {
        ldrX(g, 0, (int32_t)slot);
        loadLong(g, 1, index, indexSlot);
        if (size != 1)
        {
            constantW(g, x(rTemp), size);
            put(g, rrr(0x9B007C00u, 1, 1, x(rTemp)));
        }
        put(g, rrr(subtract ? 0xCB000000u : 0x8B000000u, 0, 0, 1));
        strX(g, 0, (int32_t)slot);
    }

    void subtractPointers(G& g) const { put(g, rrr(0xCB000000u, 0, 1, 0)); }

    bool returnsByAddress(Type* t) const { return inMemory(t); }
    uint32_t thisRegister(bool) const { return rArg0; }

    void enterFrame(G& g, uint32_t frameSize) const
    {
        addConstant(g, kSp, kSp, -(int32_t)frameSize);
        strX(g, kFramePointer, (int32_t)g.outArea);
        strX(g, kLink, (int32_t)g.outArea + 8);
        addConstant(g, kFramePointer, kSp, (int32_t)g.outArea);
    }

    void saveRegisters(G& g) const { registerPairs(g, 0xA9000000u, 0x6D000000u); }
    void restoreRegisters(G& g) const { registerPairs(g, 0xA9400000u, 0x6D400000u); }

    void leaveFrame(G& g) const
    {
        ldrX(g, kFramePointer, (int32_t)g.outArea);
        ldrX(g, kLink, (int32_t)g.outArea + 8);
        addConstant(g, kSp, kSp, (int32_t)g.frameSize);
        put(g, kRet);
    }

    void spillArgs(G& g, bool widen) const
    {
        uint32_t save = temp(g, argSave);
        if (g.hiddenRet)
            strX(g, kResultAddress, (int32_t)g.retPtrSlot);
        Arguments places;
        for (uint32_t i = 0; i < g.argCount; ++i)
        {
            ArgumentPlace p = placeOf(places, g.argTypes[i]);
            if (p.kind == ArgumentPlace::stack)
                continue;
            if (inMemory(g.argTypes[i]))
                strX(g, p.index, (int32_t)(save + p.index * 8));
            else
                valueRegisters(g, g.argTypes[i], p.index, g.argOff[i], false, widen);
        }
        places = Arguments();
        for (uint32_t i = 0; i < g.argCount; ++i)
        {
            Type* t = g.argTypes[i];
            ArgumentPlace p = placeOf(places, t);
            uint32_t home = g.argOff[i];
            uint32_t from = g.frameSize + p.index;
            if (inMemory(t))
            {
                ldrX(g, x(rBase), (int32_t)(p.kind == ArgumentPlace::stack ? from : save + p.index * 8));
                copyMem(g, rFrame, (int32_t)home, rBase, 0, valueSize(t));
            }
            else if (p.kind == ArgumentPlace::stack)
                copySmall(g, rFrame, (int32_t)home, rFrame, (int32_t)from, valueSize(t));
        }
    }

    void marshal(G& g, ArgSrc* src, uint32_t count, bool hiddenRet, uint32_t retTemp) const
    {
        if (hiddenRet)
            addConstant(g, kResultAddress, kSp, (int32_t)retTemp);
        Arguments places;
        for (uint32_t i = 0; i < count; ++i)
        {
            const ArgSrc& a = src[i];
            SType want = a.declared ? stOf(a.declared) : a.s;
            if (want.k == skVal)
            {
                if (a.s.k != skVal)
                    fail("value type argument from a non-value in", g.m->key);
                passStruct(g, want.t, a.off, placeOf(places, want.t));
                continue;
            }
            if (want.k == skR4 || want.k == skR8)
            {
                ArgumentPlace p = places.vectors(1, 8);
                bool onStack = p.kind == ArgumentPlace::stack;
                uint32_t f = onStack ? 17 : p.index + 1;
                loadFloat(g, a.s.k, a.off, f, want.k);
                if (onStack)
                    storeFloat(g, want.k, f, p.index);
                continue;
            }
            ArgumentPlace p = places.integers(1);
            bool onStack = p.kind == ArgumentPlace::stack;
            uint32_t reg = onStack ? (uint32_t)rTemp : rArg0 + p.index;
            if (isLong(want.k))
                loadLong(g, x(reg), a.s.k, a.off);
            else
            {
                ldrW(g, x(reg), (int32_t)a.off);
                if (a.declared)
                    narrowReg(g, a.declared, reg);
            }
            if (onStack)
                strX(g, x(reg), (int32_t)p.index);
        }
        if (places.stackSize() > g.outArea)
            g.outArea = places.stackSize();
    }

    void storeResult(G& g, Type* ret, uint32_t dst) const
    {
        if (stOf(ret).k == skI4)
            narrowReg(g, ret, rArg0);
        valueRegisters(g, ret, 0, dst, false, true);
    }

    void loadReturn(G& g, SType v, uint32_t src) const
    {
        SType s = stOf(g.retType);
        if (s.k == skVal)
            valueRegisters(g, g.retType, 0, src, true, true);
        else if (s.k == skR4 || s.k == skR8)
            loadFloat(g, v.k, src, 1, s.k);
        else if (isLong(s.k))
            loadLong(g, 0, v.k, src);
        else
        {
            ldrW(g, 0, (int32_t)src);
            narrowReg(g, g.retType, rArg0);
        }
    }

    void saveResult(G& g, Type* ret, uint32_t at) const { valueRegisters(g, ret, 0, at, false, true); }
    void restoreResult(G& g, Type* ret, uint32_t at) const { valueRegisters(g, ret, 0, at, true, true); }

    void enterTry(G& g, uint32_t frame, int32_t body) const
    {
        int32_t tryTop = (int32_t)g.c->rt.tryTop;
        uint32_t thread = x(rBase), record = x(rCall), value = x(rTemp);
        threadBase(g, rBase);
        addConstant(g, record, kSp, (int32_t)frame);
        ldrX(g, value, tryTop, thread);
        strX(g, value, 0, record);
        strX(g, record, tryTop, thread);
        strX(g, kFramePointer, 8, record);
        uint32_t receiverAt = g.words.count;
        put(g, 0);
        strX(g, value, 16, record);
        addConstant(g, value, kSp, 0);
        strX(g, value, 24, record);
        branch(g, body);
        g.words[receiverAt] = 0x10000000u | ((g.words.count - receiverAt) << 5) | value;
    }

    void thunk(Compiler& c, bool, uint32_t addr, Method* m) const
    {
        c.out.code.push(0x91000000u | (kBoxData << 10));
        c.out.codeFix.push(Fix{c.out.code.count * 4, fxCall, addr, m});
        c.out.code.push(jumpWord());
    }

private:
    static bool inMemory(Type* t)
    {
        FloatStruct f;
        return t->kind == kValue && valueSize(t) > 16 && !floatStruct(t, f);
    }

    static ArgumentPlace placeOf(Arguments& places, Type* t)
    {
        SK k = stOf(t).k;
        if (k == skR4 || k == skR8)
            return places.vectors(1, 8);
        FloatStruct f;
        if (k != skVal || inMemory(t))
            return places.integers(1);
        if (floatStruct(t, f))
            return places.vectors(f.count, valueSize(t));
        return places.integers((valueSize(t) + 7) / 8);
    }

    static void integerRegister(G& g, uint32_t reg, uint32_t at, bool load)
    {
        load ? ldrX(g, reg, (int32_t)at) : strX(g, reg, (int32_t)at);
    }

    void valueRegisters(G& g, Type* t, uint32_t first, uint32_t at, bool load, bool widen) const
    {
        SK k = stOf(t).k;
        FloatStruct f;
        if (k == skR4 || k == skR8)
            f = FloatStruct{k == skR4 ? pR4 : pR8, 1};
        else if (k != skVal || !floatStruct(t, f))
            f = FloatStruct{pNone, 0};
        if (f.count)
        {
            bool wide = f.kind == pR8;
            for (uint32_t i = 0; i < f.count; ++i)
            {
                int32_t off = (int32_t)(at + i * primSize(f.kind));
                load ? loadV(g, wide, first + i, off) : storeV(g, wide, first + i, off);
            }
            return;
        }
        if (k == skVal)
        {
            for (uint32_t i = 0; i * 8 < valueSize(t); ++i)
                integerRegister(g, first + i, at + i * 8, load);
            return;
        }
        if (isLong(k))
            integerRegister(g, first, at, load);
        else if (load)
            ldrW(g, first, (int32_t)at);
        else
            storeSmall(g, widen || t->kind != kPrim ? 4 : primSize(t->prim), rArg0 + first, (int32_t)at, rFrame);
    }

    void passStruct(G& g, Type* t, uint32_t off, ArgumentPlace p) const
    {
        bool onStack = p.kind == ArgumentPlace::stack;
        if (inMemory(t))
        {
            uint32_t reg = onStack ? x(rTemp) : p.index;
            addConstant(g, reg, kSp, (int32_t)off);
            if (onStack)
                strX(g, reg, (int32_t)p.index);
        }
        else if (onStack)
            copySmall(g, rFrame, (int32_t)p.index, rFrame, (int32_t)off, valueSize(t));
        else
            valueRegisters(g, t, p.index, off, true, true);
    }

    void integerOp(G& g, uint32_t op, uint32_t size, uint32_t div, uint32_t divU, uint32_t rem, uint32_t remU) const
    {
        switch (op)
        {
            case 0x58: put(g, rrr(0x0B000000u, 0, 0, 1) | size); return;
            case 0x59: put(g, rrr(0x4B000000u, 0, 0, 1) | size); return;
            case 0x5A: put(g, rrr(0x1B007C00u, 0, 0, 1) | size); return;
            case 0x5B: call(g, div, 0); return;
            case 0x5C: call(g, divU, 0); return;
            case 0x5D: call(g, rem, 0); return;
            case 0x5E: call(g, remU, 0); return;
            case 0x5F: put(g, rrr(0x0A000000u, 0, 0, 1) | size); return;
            case 0x60: put(g, rrr(0x2A000000u, 0, 0, 1) | size); return;
            case 0x61: put(g, rrr(0x4A000000u, 0, 0, 1) | size); return;
            case 0x62: put(g, rrr(0x1AC02000u, 0, 0, 1) | size); return;
            case 0x63: put(g, rrr(0x1AC02800u, 0, 0, 1) | size); return;
            case 0x64: put(g, rrr(0x1AC02400u, 0, 0, 1) | size); return;
            default: failf("unsupported integer operator", op);
        }
    }

    static void registerPairs(G& g, uint32_t integers, uint32_t vectors)
    {
        addConstant(g, kScratch, kSp, (int32_t)g.nvBase);
        uint32_t slot = 0;
        for (uint32_t r = 19; r <= 27; r += 2, slot += 2)
            put(g, integers | (slot << 15) | ((r + 1) << 10) | (kScratch << 5) | r);
        for (uint32_t v = 8; v <= 14; v += 2, slot += 2)
            put(g, vectors | (slot << 15) | ((v + 1) << 10) | (kScratch << 5) | v);
    }
};

}

const Target& switch2Target()
{
    static constexpr Arm64 instance;
    return instance;
}

}
