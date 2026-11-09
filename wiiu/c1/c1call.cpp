#include "c1impl.h"

namespace c1
{

struct ArgSrc
{
    SType s;
    uint32_t off;
    Type* declared;
};

static uint32_t helperAddr(const char* name)
{
    uint32_t addr = runtimeSymbol(name);
    if (!addr)
        fail("the game lacks", name);
    return addr;
}

uint32_t methodCallAddr(Compiler& c, Method* m, bool* viaC1)
{
    *viaC1 = false;
    if (!m->replace && m->known && m->known->addr && (m->known->flags & (mmCode | mmRtNative | mmStub)))
        return m->known->addr;
    if (m->cafeEntry && !(m->known && m->known->addr && (m->known->flags & mmCode)))
    {
        uint32_t* entry = (uint32_t*)c.w->map.runtime.get(m->cafeEntry);
        if (!entry || !*entry || *entry >= 0x10000000u)
            fail("native import not available to mod code:", m->cafeEntry);
        return *entry;
    }
    c.enqueue(m);
    *viaC1 = true;
    return 0;
}

static SType declaredSt(Type* t)
{
    return stOf(t);
}

static void marshal(G& g, ArgSrc* src, uint32_t count, bool hiddenRet, uint32_t retTemp)
{
    uint32_t gr = 3, fr = 1, stackAt = 8;
    if (hiddenRet)
    {
        addi(g, 3, 1, (int32_t)retTemp);
        gr = 4;
    }
    for (uint32_t i = 0; i < count; ++i)
    {
        SType want = src[i].declared ? declaredSt(src[i].declared) : src[i].s;
        SType have = src[i].s;
        uint32_t off = src[i].off;
        switch (want.k)
        {
            case skI8:
                if ((gr - 3) & 1)
                    ++gr;
                if (gr <= 9)
                {
                    if (have.k == skI8)
                    {
                        lwz(g, gr, (int32_t)off);
                        lwz(g, gr + 1, (int32_t)off + 4);
                    }
                    else
                    {
                        lwz(g, gr + 1, (int32_t)off);
                        put(g, iX(gr + 1, gr, 0, 824) | (31u << 11));
                    }
                    gr += 2;
                }
                else
                {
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
                        put(g, iX(0, 0, 0, 824) | (31u << 11));
                        stw(g, 0, (int32_t)stackAt);
                    }
                    stackAt += 8;
                }
                break;
            case skR4:
            case skR8:
            {
                uint32_t f = fr <= 8 ? fr : 13;
                if (have.k == skR4)
                    put(g, iD(opLfs, f, 1, (int32_t)off));
                else if (have.k == skR8)
                    put(g, iD(opLfd, f, 1, (int32_t)off));
                else
                    fail("float argument from a non-float value in", g.m->key);
                if (want.k == skR4 && have.k == skR8)
                    put(g, iF(63, f, 0, f, 0, 12));
                if (fr <= 8)
                    ++fr;
                else
                {
                    if (want.k == skR8)
                        stackAt = (stackAt + 7) & ~7u;
                    put(g, iD(want.k == skR4 ? opStfs : opStfd, f, 1, (int32_t)stackAt));
                    stackAt += want.k == skR4 ? 4 : 8;
                }
                break;
            }
            case skVal:
                if (have.k != skVal)
                    fail("value type argument from a non-value in", g.m->key);
                if (gr <= 10)
                    addi(g, gr++, 1, (int32_t)off);
                else
                {
                    addi(g, 0, 1, (int32_t)off);
                    stw(g, 0, (int32_t)stackAt);
                    stackAt += 4;
                }
                break;
            default:
            {
                uint32_t r = gr <= 10 ? gr : 0;
                lwz(g, r, (int32_t)off + (have.k == skI8 ? 4 : 0));
                if (src[i].declared && src[i].declared->kind == kPrim)
                    narrowReg(g, src[i].declared, r);
                if (gr <= 10)
                    ++gr;
                else
                {
                    stw(g, 0, (int32_t)stackAt);
                    stackAt += 4;
                }
                break;
            }
        }
    }
    if (stackAt > 8 && stackAt - 8 > g.outArea)
        g.outArea = stackAt - 8;
}

static void storeResult(G& g, Type* ret, uint32_t depth, bool hiddenRet, uint32_t retTemp)
{
    if (ret->kind == kPrim && ret->prim == pVoid)
        return;
    SType s = stOf(ret);
    push(g, s);
    uint32_t dst = slotAt(g, depth);
    switch (s.k)
    {
        case skI8:
            stw(g, 3, (int32_t)dst);
            stw(g, 4, (int32_t)dst + 4);
            return;
        case skR4: put(g, iD(opStfs, 1, 1, (int32_t)dst)); return;
        case skR8: put(g, iD(opStfd, 1, 1, (int32_t)dst)); return;
        case skVal:
        {
            uint32_t size = valueSize(ret);
            if (hiddenRet)
            {
                copyMem(g, 1, (int32_t)dst, 1, (int32_t)retTemp, size);
                return;
            }
            uint32_t t = g.scratch;
            stw(g, 3, (int32_t)t);
            stw(g, 4, (int32_t)t + 4);
            uint32_t at = size <= 4 ? 4 - size : 8 - size;
            copyMem(g, 1, (int32_t)dst, 1, (int32_t)(t + at), size);
            return;
        }
        default:
            narrowReg(g, ret, 3);
            stw(g, 3, (int32_t)dst);
            return;
    }
}

static void callVia(G& g, uint32_t ptrReg)
{
    put(g, iX(ptrReg, 9, 0, 467) | (0u << 11));
    put(g, 0x4E800421u);
}

static uint32_t ctrMove(uint32_t reg)
{
    return (31u << 26) | (reg << 21) | (9u << 16) | (467u << 1);
}

static void callCtr(G& g, uint32_t reg)
{
    put(g, ctrMove(reg));
    put(g, 0x4E800421u);
}

static bool isNullable(Type* t)
{
    return t->kind == kValue && t->argCount == 1 && sameText(t->fullName, "System.Nullable`1");
}

static bool implementsGeneric(Type* t, const char* iface)
{
    Type* holder = t->kind == kPrim ? holderOf(t->prim) : (t->kind == kClass || t->kind == kValue) ? t : 0;
    if (!holder)
        return false;
    Vec<Type*>& ifaces = interfacesOf(holder);
    for (uint32_t i = 0; i < ifaces.count; ++i)
        if (sameText(ifaces[i]->name, iface) && ifaces[i]->argCount == 1 && ifaces[i]->args[0] == t)
            return true;
    return false;
}

static bool hasRefsType(Type* t)
{
    return isRef(t) || (t->kind == kValue && containsRefs(t));
}

static void singleton(G& g, const char* yes, const char* no, const char* iface, Type* arg)
{
    const char* name = implementsGeneric(arg, iface) ? yes : no;
    Type* core = findCore("System.Collections.Generic", name);
    if (!core)
        fail("framework lacks", name);
    Type* args[1] = {arg};
    Type* inst = typeFromDef(core->asmb, core->row, args, 1);
    g.c->instantiate(inst);
    requireLayout(inst);
    uint32_t* known = (uint32_t*)g.c->w->map.singletons.get(inst->key);
    uint32_t slot;
    if (known && *known)
        slot = *known;
    else
    {
        if (!inst->singleton)
            inst->singleton = g.c->out.dataBase + g.c->dataAlloc(4, 4);
        slot = inst->singleton;
    }
    uint32_t d = g.stack.count;
    push(g, SType{skRef, inst});
    loadAddr(g, 3, slot);
    li32(g, 4, (int32_t)inst->size);
    loadAddr(g, 5, g.c->rtOf(inst));
    callAbs(g, helperAddr("rt_singleton"));
    stw(g, 3, (int32_t)slotAt(g, d));
}

static void fvalue(G& g, uint32_t depth, uint32_t f)
{
    SType s = g.stack[depth];
    if (s.k == skR4)
        put(g, iD(opLfs, f, 1, (int32_t)slotAt(g, depth)));
    else
        put(g, iD(opLfd, f, 1, (int32_t)slotAt(g, depth)));
}

static void blobInit(G& g, Field* f, Type* elem, uint32_t arrDepth, bool md)
{
    if (!f || !f->rva)
        fail("InitializeArray without field data in", g.m->key);
    uint32_t es = valueSize(elem);
    if (elem->kind != kPrim || !es)
        fail("InitializeArray on a non-primitive array in", g.m->key);
    Type* ft = f->type;
    uint32_t size = valueSize(ft);
    const uint8_t* raw = f->owner->asmb->rva(f->rva);
    uint32_t at = g.c->dataAlloc(size ? size : 1, 8);
    for (uint32_t i = 0; i + es <= size; i += es)
        for (uint32_t b = 0; b < es; ++b)
            g.c->out.data[at + i + b] = raw[i + es - 1 - b];
    lwz(g, 3, (int32_t)slotAt(g, arrDepth));
    if (md)
    {
        callAbs(g, helperAddr("rt_md_data"));
    }
    else
        addi(g, 3, 3, 8);
    loadAddr(g, 4, g.c->out.dataBase + at);
    li32(g, 5, (int32_t)((size / es) * es));
    callAbs(g, g.c->rt.memCopy);
}

bool emitIntrinsic(G& g, Method* t, bool isNew)
{
    if (isNew)
        return false;
    const char* owner = fullName(t->owner);
    const char* n = t->name;
    uint32_t argc = t->paramCount + (t->isStatic ? 0 : 1);
    if ((sameText(n, "get_IsSupported") || sameText(n, "get_IsHardwareAccelerated")) &&
        (textLen(owner) >= 25 && sameBytes(owner, "System.Runtime.Intrinsics", 25)))
    {
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        put(g, iD(opAddi, 3, 0, 0));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if ((sameText(n, "get_IsSupported") || sameText(n, "get_IsHardwareAccelerated")) && (textLen(owner) >= 21 && sameBytes(owner, "System.Numerics.Vector", 21)))
    {
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        put(g, iD(opAddi, 3, 0, 0));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    Text key;
    key.add(owner);
    key.addChar('.');
    key.add(n);
    const char* k = key.data;
    if (sameText(k, "System.Object..ctor") || sameText(k, "System.ValueType..ctor"))
    {
        pop(g);
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        lwz(g, 3, (int32_t)slotAt(g, d));
        callAbs(g, g.c->rt.objHash);
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Collections.Generic.EqualityComparer`1.get_Default"))
    {
        singleton(g, "GenericEqualityComparer`1", "ObjectEqualityComparer`1", "IEquatable`1", t->owner->args[0]);
        return true;
    }
    if (sameText(k, "System.Collections.Generic.Comparer`1.get_Default"))
    {
        singleton(g, "GenericComparer`1", "ObjectComparer`1", "IComparable`1", t->owner->args[0]);
        return true;
    }
    if (sameText(k, "System.Collections.Generic.ArraySortHelper`1.get_Default"))
    {
        singleton(g, "GenericArraySortHelper`1", "ArraySortHelper`1", "IComparable`1", t->owner->args[0]);
        return true;
    }
    if (sameText(k, "System.Collections.Generic.EqualityComparer`1.Equals") && argc == 3)
    {
        Type* kt = t->owner->args[0];
        SType kst = stOf(kt);
        if (kst.k == skR4 || kst.k == skR8 || isRef(kt) || kst.k == skPtr)
            return false;
        if (kst.k == skVal)
        {
            Method* eq = findMethodByName(kt, "Equals", 1);
            if (!eq || eq->params[0] != kt)
                return false;
            uint32_t d = g.stack.count - 3;
            ArgSrc src[2];
            src[0] = ArgSrc{SType{skPtr, byRefOf(kt)}, temp(g, 4), 0};
            addi(g, 3, 1, (int32_t)slotAt(g, d + 1));
            stw(g, 3, (int32_t)src[0].off);
            src[1] = ArgSrc{g.stack[d + 2], slotAt(g, d + 2), kt};
            marshal(g, src, 2, false, 0);
            callMethod(g, eq);
            pop(g);
            pop(g);
            pop(g);
            storeResult(g, eq->ret, d, false, 0);
            return true;
        }
        SType b = pop(g);
        SType a = pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        if (a.k == skI8)
        {
            lwz(g, 3, (int32_t)slotAt(g, d + 1));
            lwz(g, 4, (int32_t)slotAt(g, d + 1) + 4);
            lwz(g, 5, (int32_t)slotAt(g, d + 2));
            lwz(g, 6, (int32_t)slotAt(g, d + 2) + 4);
            put(g, iX(3, 3, 5, 316));
            put(g, iX(4, 4, 6, 316));
            put(g, iX(3, 3, 4, 444));
            put(g, iD(opCmpi, 0, 3, 0));
        }
        else
        {
            lwz(g, 3, (int32_t)slotAt(g, d + 1));
            lwz(g, 4, (int32_t)slotAt(g, d + 2));
            put(g, iX(0, 3, 4, 32));
        }
        (void)b;
        push(g, SType{skI4, primType(pI4)});
        put(g, iD(opAddi, 3, 0, 1));
        put(g, (16u << 26) | (12u << 21) | (2u << 16) | 8u);
        put(g, iD(opAddi, 3, 0, 0));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Collections.Generic.EqualityComparer`1.GetHashCode") && argc == 2)
    {
        Type* kt = t->owner->args[0];
        if (kt->kind != kPrim || !(kt->prim == pI4 || kt->prim == pU4 || kt->prim == pI8 || kt->prim == pU8 || kt->prim == pChar))
            return false;
        SType a = pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        if (a.k == skI8)
        {
            lwz(g, 3, (int32_t)slotAt(g, d + 1));
            lwz(g, 4, (int32_t)slotAt(g, d + 1) + 4);
            put(g, iX(4, 3, 3, 316));
        }
        else
        {
            lwz(g, 3, (int32_t)slotAt(g, d + 1));
            if (kt->prim == pChar)
            {
                put(g, iRlwinm(4, 3, 16, 0, 15));
                put(g, iX(3, 3, 4, 444));
            }
        }
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Object.GetType"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skRef, g.c->w->object});
        lwz(g, 3, (int32_t)slotAt(g, d));
        nullCheck(g, 3);
        put(g, iD(opLwz, 3, 3, 0));
        callAbs(g, g.c->rt.typeFor);
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.BitConverter.UInt64BitsToDouble") || sameText(k, "System.BitConverter.Int64BitsToDouble"))
    {
        pop(g);
        push(g, SType{skR8, primType(pR8)});
        return true;
    }
    if (sameText(k, "System.BitConverter.DoubleToUInt64Bits") || sameText(k, "System.BitConverter.DoubleToInt64Bits"))
    {
        pop(g);
        push(g, SType{skI8, primType(pI8)});
        return true;
    }
    if (sameText(k, "System.BitConverter.UInt32BitsToSingle") || sameText(k, "System.BitConverter.Int32BitsToSingle"))
    {
        pop(g);
        push(g, SType{skR4, primType(pR4)});
        return true;
    }
    if (sameText(k, "System.BitConverter.SingleToUInt32Bits") || sameText(k, "System.BitConverter.SingleToInt32Bits"))
    {
        SType a = pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        if (a.k == skR8)
        {
            put(g, iD(opLfd, 1, 1, (int32_t)slotAt(g, d)));
            put(g, iF(63, 1, 0, 1, 0, 12));
            put(g, iD(opStfs, 1, 1, (int32_t)slotAt(g, d)));
        }
        return true;
    }
    if (sameText(k, "System.String.get_Chars"))
    {
        SType i = pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pChar)});
        lwz(g, 11, (int32_t)slotAt(g, d));
        nullCheck(g, 11);
        lwz(g, 4, (int32_t)slotAt(g, d + 1) + (i.k == skI8 ? 4 : 0));
        put(g, iD(opLwz, 0, 11, (int32_t)g.c->rt.stringLength));
        put(g, iX(0, 4, 0, 32));
        throwIf(g, cGeU, 1);
        put(g, iX(4, 4, 4, 266));
        put(g, iX(11, 11, 4, 266));
        put(g, iD(opLhz, 3, 11, (int32_t)g.c->rt.stringChars));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Math.Abs") || sameText(k, "System.MathF.Abs"))
    {
        SType a = topAt(g, 0);
        uint32_t s = slotAt(g, g.stack.count - 1);
        if (a.k == skR4 || a.k == skR8)
        {
            fvalue(g, g.stack.count - 1, 1);
            put(g, iF(63, 1, 0, 1, 0, 264));
            put(g, iD(a.k == skR4 ? opStfs : opStfd, 1, 1, (int32_t)s));
            return true;
        }
        if (a.k == skI8)
        {
            lwz(g, 3, (int32_t)s);
            lwz(g, 4, (int32_t)s + 4);
            put(g, iD(opCmpi, 0, 3, 0));
            bcSkip3:
            put(g, (16u << 26) | (4u << 21) | (0u << 16) | 12u);
            put(g, iD(opSubfic, 4, 4, 0));
            put(g, iX(3, 3, 0, 200));
            stw(g, 3, (int32_t)s);
            stw(g, 4, (int32_t)s + 4);
            return true;
        }
        lwz(g, 3, (int32_t)s);
        li32(g, 4, (int32_t)0x80000000u);
        put(g, iX(0, 3, 4, 0));
        throwIf(g, cEq, 4);
        put(g, iD(opCmpi, 0, 3, 0));
        put(g, (16u << 26) | (4u << 21) | (0u << 16) | 8u);
        put(g, iX(3, 3, 0, 104));
        stw(g, 3, (int32_t)s);
        return true;
    }
    if (sameText(k, "System.Math.Sqrt") || sameText(k, "System.MathF.Sqrt") || sameText(k, "System.Math.Floor") || sameText(k, "System.MathF.Floor") || sameText(k, "System.Math.Ceiling"))
    {
        bool single = owner[11] == 'F';
        const char* fn = n[0] == 'S' ? (single ? "sqrtf" : "sqrt") : n[0] == 'F' ? (single ? "rt_floorf" : "rt_floor") : "rt_ceil";
        uint32_t d = g.stack.count - 1;
        fvalue(g, d, 1);
        pop(g);
        callAbs(g, helperAddr(fn));
        push(g, SType{single ? skR4 : skR8, primType(single ? pR4 : pR8)});
        put(g, iD(single ? opStfs : opStfd, 1, 1, (int32_t)slotAt(g, d)));
        return true;
    }
    if (sameText(k, "System.Type.GetTypeFromHandle"))
    {
        SType h = pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skRef, h.t});
        lwz(g, 3, (int32_t)slotAt(g, d));
        callAbs(g, g.c->rt.typeFor);
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Type.get_IsValueType"))
    {
        SType a = pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        if (a.t && a.t->kind != kClass)
        {
            li32(g, 3, isValueType(a.t) ? 1 : 0);
            stw(g, 3, (int32_t)slotAt(g, d));
            return true;
        }
        lwz(g, 3, (int32_t)slotAt(g, d));
        callAbs(g, helperAddr("k_type_is_value"));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Type.op_Equality") || sameText(k, "System.Type.op_Inequality"))
    {
        pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        lwz(g, 3, (int32_t)slotAt(g, d));
        lwz(g, 4, (int32_t)slotAt(g, d + 1));
        put(g, iX(0, 3, 4, 32));
        bool eq = n[3] == 'E';
        put(g, iD(opAddi, 3, 0, 1));
        put(g, (16u << 26) | ((eq ? 12u : 4u) << 21) | (2u << 16) | 8u);
        put(g, iD(opAddi, 3, 0, 0));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.InitializeArray"))
    {
        SType f = pop(g);
        SType arr = pop(g);
        uint32_t d = g.stack.count;
        g.stack.push(arr);
        Type* elem = arr.t && arr.t->kind == kArray ? arr.t->elem : arr.t && arr.t->kind == kMdArray ? arr.t->elem : 0;
        if (!elem)
            fail("InitializeArray without an array type in", g.m->key);
        blobInit(g, f.field, elem, d, arr.t->kind == kMdArray);
        g.stack.pop();
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences"))
    {
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        li32(g, 3, hasRefsType(t->margs[0]) ? 1 : 0);
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.IsBitwiseEquatable"))
    {
        Type* bt = t->margs[0];
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        li32(g, 3, bt->kind == kPrim && bt->prim != pR4 && bt->prim != pR8 ? 1 : 0);
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.IsKnownConstant"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        put(g, iD(opAddi, 3, 0, 0));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.CreateSpan"))
    {
        SType f = pop(g);
        Type* elem = t->margs[0];
        Type* span = t->ret;
        requireLayout(span);
        Field* ref = 0;
        Field* len = 0;
        for (uint32_t i = 0; i < span->fields.count; ++i)
        {
            if (sameText(span->fields[i]->name, "_reference"))
                ref = span->fields[i];
            else if (sameText(span->fields[i]->name, "_length"))
                len = span->fields[i];
        }
        if (!ref || !len || !f.field || !f.field->rva)
            fail("CreateSpan layout not understood in", g.m->key);
        uint32_t es = valueSize(elem);
        uint32_t size = valueSize(f.field->type);
        const uint8_t* raw = f.field->owner->asmb->rva(f.field->rva);
        uint32_t at = g.c->dataAlloc(size ? size : 1, 8);
        for (uint32_t i = 0; i + es <= size; i += es)
            for (uint32_t b = 0; b < es; ++b)
                g.c->out.data[at + i + b] = raw[i + es - 1 - b];
        uint32_t d = g.stack.count;
        push(g, SType{skVal, span});
        uint32_t s = slotAt(g, d);
        zeroMem(g, 1, (int32_t)s, valueSize(span));
        loadAddr(g, 3, g.c->out.dataBase + at);
        stw(g, 3, (int32_t)(s + ref->offset));
        li32(g, 3, (int32_t)(size / es));
        stw(g, 3, (int32_t)(s + len->offset));
        return true;
    }
    if (sameText(k, "System.Activator.CreateInstance") && t->margCount == 1 && argc == 0)
    {
        Type* made = t->margs[0];
        uint32_t d = g.stack.count;
        if (made->kind == kPrim || made->kind == kValue)
        {
            push(g, stOf(made));
            zeroMem(g, 1, (int32_t)slotAt(g, d), stSize(stOf(made)));
            return true;
        }
        Method* ctor = findMethodByName(made, ".ctor", 0);
        if (!ctor)
            fail("CreateInstance without a default constructor:", made->key);
        g.c->instantiate(made);
        requireLayout(made);
        push(g, SType{skRef, made});
        li32(g, 3, (int32_t)made->size);
        loadAddr(g, 4, g.c->rtOf(made));
        callAbs(g, g.c->rt.newObj);
        stw(g, 3, (int32_t)slotAt(g, d));
        callMethod(g, ctor);
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject") && argc == 1)
    {
        SType a = pop(g);
        Type* made = a.t;
        if (!made || made == t->params[0] || made->kind != kClass || made->isAbstract || made->isInterface || made->isString || made->isDelegate)
            fail("GetUninitializedObject needs typeof of a concrete class in", g.m->key);
        uint32_t d = g.stack.count;
        g.c->instantiate(made);
        requireLayout(made);
        push(g, SType{skRef, made});
        li32(g, 3, (int32_t)made->size);
        loadAddr(g, 4, g.c->rtOf(made));
        callAbs(g, g.c->rt.newObj);
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference") && t->margCount == 1)
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skPtr, byRefOf(t->margs[0])});
        lwz(g, 3, (int32_t)slotAt(g, d));
        addi(g, 3, 3, 8);
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Array.Copy") && (argc == 5 || argc == 3))
    {
        for (uint32_t i = 0; i < argc; ++i)
            pop(g);
        uint32_t d = g.stack.count;
        if (argc == 5)
        {
            for (uint32_t i = 0; i < 5; ++i)
                lwz(g, 3 + i, (int32_t)slotAt(g, d + i));
            callAbs(g, g.c->rt.arrayCopy);
        }
        else
        {
            lwz(g, 3, (int32_t)slotAt(g, d));
            put(g, iD(opAddi, 4, 0, 0));
            lwz(g, 5, (int32_t)slotAt(g, d + 1));
            put(g, iD(opAddi, 6, 0, 0));
            lwz(g, 7, (int32_t)slotAt(g, d + 2));
            callAbs(g, g.c->rt.arrayCopy);
        }
        return true;
    }
    if (sameText(k, "System.Array.Clear") && argc == 3)
    {
        pop(g);
        pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        lwz(g, 3, (int32_t)slotAt(g, d));
        lwz(g, 4, (int32_t)slotAt(g, d + 1));
        lwz(g, 5, (int32_t)slotAt(g, d + 2));
        callAbs(g, g.c->rt.arrayClear);
        return true;
    }
    return false;
}

static bool unsafeOp(G& g, Method* t, uint32_t argc)
{
    Type* first = t->margCount > 0 ? t->margs[0] : 0;
    const char* n = t->name;
    if ((sameText(n, "As") || sameText(n, "AsRef") || sameText(n, "AsPointer")) && argc == 1)
    {
        SType a = pop(g);
        Type* rt = t->ret;
        SType r = stOf(rt);
        if (r.k == skVal || a.k == skVal)
            fail("Unsafe.As on a value in", g.m->key);
        push(g, r);
        return true;
    }
    if (sameText(n, "Add") || sameText(n, "Subtract"))
    {
        SType b = pop(g);
        SType a = pop(g);
        uint32_t d = g.stack.count;
        push(g, a);
        lwz(g, 3, (int32_t)slotAt(g, d));
        lwz(g, 4, (int32_t)slotAt(g, d + 1) + (b.k == skI8 ? 4 : 0));
        li32(g, 0, (int32_t)valueSize(first));
        put(g, iX(4, 4, 0, 235));
        put(g, n[0] == 'A' ? iX(3, 3, 4, 266) : iX(3, 4, 3, 40));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(n, "AddByteOffset") || sameText(n, "SubtractByteOffset"))
    {
        SType b = pop(g);
        SType a = pop(g);
        uint32_t d = g.stack.count;
        push(g, a);
        lwz(g, 3, (int32_t)slotAt(g, d));
        lwz(g, 4, (int32_t)slotAt(g, d + 1) + (b.k == skI8 ? 4 : 0));
        put(g, n[0] == 'A' ? iX(3, 3, 4, 266) : iX(3, 4, 3, 40));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(n, "ByteOffset"))
    {
        pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI)});
        lwz(g, 3, (int32_t)slotAt(g, d));
        lwz(g, 4, (int32_t)slotAt(g, d + 1));
        put(g, iX(3, 3, 4, 40));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(n, "NullRef"))
    {
        uint32_t d = g.stack.count;
        push(g, SType{skPtr, t->ret});
        put(g, iD(opAddi, 3, 0, 0));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(n, "IsNullRef") || sameText(n, "AreSame") || sameText(n, "IsAddressLessThan") || sameText(n, "IsAddressGreaterThan"))
    {
        bool unary = sameText(n, "IsNullRef");
        if (!unary)
            pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        lwz(g, 3, (int32_t)slotAt(g, d));
        if (unary)
            put(g, iD(opCmpli, 0, 3, 0));
        else
        {
            lwz(g, 4, (int32_t)slotAt(g, d + 1));
            put(g, iX(0, 3, 4, 32));
        }
        uint32_t bi = unary || n[0] == 'A' ? 2 : sameText(n, "IsAddressLessThan") ? 0 : 1;
        put(g, iD(opAddi, 3, 0, 1));
        put(g, (16u << 26) | (12u << 21) | (bi << 16) | 8u);
        put(g, iD(opAddi, 3, 0, 0));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(n, "SizeOf"))
    {
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        li32(g, 3, (int32_t)valueSize(first));
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(n, "ReadUnaligned") || sameText(n, "Read"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        lwz(g, 11, (int32_t)slotAt(g, d));
        push(g, stOf(first));
        loadTyped(g, first, 11, 0, d);
        return true;
    }
    if (sameText(n, "WriteUnaligned") || sameText(n, "Write"))
    {
        SType v = pop(g);
        SType p = pop(g);
        uint32_t d = g.stack.count;
        lwz(g, 11, (int32_t)slotAt(g, d));
        g.stack.push(p);
        g.stack.push(v);
        storeTyped(g, first, 11, 0, d + 1, false);
        g.stack.pop();
        g.stack.pop();
        return true;
    }
    if (sameText(n, "SkipInit"))
    {
        pop(g);
        return true;
    }
    if (sameText(n, "CopyBlock") || sameText(n, "CopyBlockUnaligned") || sameText(n, "InitBlock") || sameText(n, "InitBlockUnaligned"))
    {
        bool copy = n[0] == 'C';
        pop(g);
        pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        lwz(g, 3, (int32_t)slotAt(g, d));
        if (copy)
        {
            lwz(g, 4, (int32_t)slotAt(g, d + 1));
            lwz(g, 5, (int32_t)slotAt(g, d + 2));
            callAbs(g, g.c->rt.memCopy);
        }
        else
        {
            lwz(g, 4, (int32_t)slotAt(g, d + 1));
            put(g, iD(opAndi, 4, 4, 0xFF));
            lwz(g, 5, (int32_t)slotAt(g, d + 2));
            callAbs(g, helperAddr("memset"));
        }
        return true;
    }
    if (sameText(n, "BitCast") && t->margCount == 2)
    {
        SType v = pop(g);
        Type* to = t->margs[1];
        uint32_t d = g.stack.count;
        uint32_t size = valueSize(to);
        push(g, stOf(to));
        if (size != valueSize(first))
        {
            li32(g, 3, 2);
            callAbs(g, g.c->rt.throwKind);
            if (stSize(stOf(to)) > stSize(v))
                zeroMem(g, 1, (int32_t)slotAt(g, d), stSize(stOf(to)));
            return true;
        }
        if (v.k == skR8 && first->kind == kPrim && first->prim == pR4)
        {
            put(g, iD(opLfd, 1, 1, (int32_t)slotAt(g, d)));
            put(g, iF(63, 1, 0, 1, 0, 12));
            put(g, iD(opStfs, 1, 1, (int32_t)slotAt(g, d)));
        }
        return true;
    }
    if (sameText(n, "Unbox"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skPtr, t->ret});
        lwz(g, 3, (int32_t)slotAt(g, d));
        addi(g, 3, 3, 8);
        stw(g, 3, (int32_t)slotAt(g, d));
        return true;
    }
    return false;
}

static bool interlocked(G& g, Method* t, uint32_t argc)
{
    if (sameText(t->name, "MemoryBarrier") || sameText(t->name, "MemoryBarrierProcessWide"))
    {
        put(g, 0x7C0004ACu);
        return true;
    }
    if (t->margCount > 1 || argc == 0)
        return false;
    Type* vt = t->margCount == 1 ? t->margs[0] : t->paramCount > 1 ? t->params[1] : t->ret;
    const char* fn;
    if (sameText(t->name, "CompareExchange")) fn = "cas";
    else if (sameText(t->name, "Exchange")) fn = "xchg";
    else if (sameText(t->name, "Add") || sameText(t->name, "ExchangeAdd")) fn = "add";
    else if (sameText(t->name, "Increment")) fn = "inc";
    else if (sameText(t->name, "Decrement")) fn = "dec";
    else if (sameText(t->name, "Read")) fn = "read";
    else if (sameText(t->name, "And")) fn = "and";
    else if (sameText(t->name, "Or")) fn = "or";
    else return false;
    SType vs = stOf(vt);
    const char* width = vs.k == skI8 ? "64" : vs.k == skRef || vs.k == skPtr ? "p" : vs.k == skI4 && valueSize(vt) == 4 ? "32" : 0;
    if (!width)
        fail("Interlocked operation width not supported in", g.m->key);
    Text name;
    name.add("rt_atomic_");
    name.add(fn);
    name.add(width);
    uint32_t addr = runtimeSymbol(name.data);
    if (!addr)
        fail("the game lacks", name.intern());
    uint32_t d = g.stack.count - argc;
    ArgSrc src[4];
    for (uint32_t i = 0; i < argc && i < 4; ++i)
        src[i] = ArgSrc{g.stack[d + i], slotAt(g, d + i), i == 0 ? 0 : vt};
    marshal(g, src, argc, false, 0);
    callAbs(g, addr);
    for (uint32_t i = 0; i < argc; ++i)
        pop(g);
    storeResult(g, t->ret, d, false, 0);
    return true;
}

static int32_t intSlot(G& g, uint32_t depth)
{
    return (int32_t)slotAt(g, depth) + (g.stack[depth].k == skI8 ? 4 : 0);
}

static void callVariadic(G& g, uint32_t addr)
{
    put(g, (19u << 26) | (6u << 21) | (6u << 16) | (6u << 11) | (193u << 1));
    callAbs(g, addr);
}

static void mdArray(G& g, Method* target, bool isNew)
{
    Type* arr = target->owner;
    Type* elem = arr->elem;
    uint32_t rank = arr->rank;
    uint32_t es = valueSize(elem);
    if (rank > 5)
        fail("multi-dimensional arrays above rank 5 are not supported in", g.m->key);
    if (elem->kind == kValue && es > 128 && containsRefs(elem))
        fail("multi-dimensional arrays of large structs with references are not supported in", g.m->key);
    if (isNew)
    {
        if (target->paramCount != rank)
            fail("multi-dimensional arrays with lower bounds are not supported in", g.m->key);
        uint32_t base = g.stack.count - rank;
        for (uint32_t i = 0; i < rank; ++i)
            lwz(g, 6 + i, intSlot(g, base + i));
        loadAddr(g, 3, g.c->rtOf(arrayOf(elem)));
        li32(g, 4, (int32_t)es);
        li32(g, 5, (int32_t)rank);
        callVariadic(g, helperAddr("rt_md_new"));
        for (uint32_t i = 0; i < rank; ++i)
            pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skRef, arr});
        stw(g, 3, (int32_t)slotAt(g, d));
        return;
    }
    bool set = sameText(target->name, "Set");
    bool get = sameText(target->name, "Get");
    uint32_t base = g.stack.count - rank - (set ? 1 : 0) - 1;
    lwz(g, 3, (int32_t)slotAt(g, base));
    li32(g, 4, (int32_t)es);
    li32(g, 5, (int32_t)rank);
    for (uint32_t i = 0; i < rank; ++i)
        lwz(g, 6 + i, intSlot(g, base + 1 + i));
    callVariadic(g, helperAddr("rt_md_addr"));
    mr(g, 11, 3);
    if (set)
    {
        storeTyped(g, elem, 11, 0, base + 1 + rank, false);
        if (isRef(elem))
        {
            mr(g, 3, 11);
            callAbs(g, g.c->rt.wbAny);
        }
        else if (elem->kind == kValue && containsRefs(elem))
        {
            mr(g, 3, 11);
            li32(g, 4, (int32_t)es);
            callAbs(g, g.c->rt.wbRange);
        }
        for (uint32_t i = 0; i < rank + 2; ++i)
            pop(g);
        return;
    }
    for (uint32_t i = 0; i < rank + 1; ++i)
        pop(g);
    uint32_t d = g.stack.count;
    if (get)
    {
        push(g, stOf(elem));
        loadTyped(g, elem, 11, 0, d);
        return;
    }
    push(g, SType{skPtr, byRefOf(elem)});
    stw(g, 11, (int32_t)slotAt(g, d));
}

void emitCall(G& g, Method* target, bool isNew, bool isVirt)
{
    Type* constrained = g.constrained;
    g.constrained = 0;
    uint32_t argc = target->paramCount + (target->isStatic || isNew ? 0 : 1);
    const char* ownerName = fullName(target->owner);
    if (target->owner->kind == kMdArray)
    {
        mdArray(g, target, isNew);
        return;
    }
    if (isNew && target->owner->isDelegate)
    {
        pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        g.c->instantiate(target->owner);
        requireLayout(target->owner);
        li32(g, 3, (int32_t)target->owner->size);
        loadAddr(g, 4, g.c->rtOf(target->owner));
        callAbs(g, g.c->rt.newObj);
        lwz(g, 4, (int32_t)slotAt(g, d));
        stw(g, 4, (int32_t)g.c->rt.delegateTarget, 3);
        lwz(g, 4, (int32_t)slotAt(g, d + 1));
        stw(g, 4, (int32_t)g.c->rt.delegateFn, 3);
        push(g, SType{skRef, target->owner});
        stw(g, 3, (int32_t)slotAt(g, d));
        return;
    }
    if (isNew && target->owner->isString)
    {
        Method* ctor = stringCtor(target);
        uint32_t d = g.stack.count - argc;
        ArgSrc* src = allocArray<ArgSrc>(argc + 1);
        for (uint32_t i = 0; i < argc; ++i)
            src[i] = ArgSrc{g.stack[d + i], slotAt(g, d + i), ctor->params[i]};
        marshal(g, src, argc, false, 0);
        callMethod(g, ctor);
        for (uint32_t i = 0; i < argc; ++i)
            pop(g);
        storeResult(g, g.c->w->string, d, false, 0);
        return;
    }
    if (!isNew && sameText(ownerName, "System.Threading.Interlocked") && interlocked(g, target, argc))
        return;
    if (!isNew && sameText(ownerName, "System.Runtime.CompilerServices.Unsafe") && unsafeOp(g, target, argc))
        return;
    if (emitIntrinsic(g, target, isNew))
        return;
    if (target->margCount > 0 && target->isVirtual && !constrained)
        fail("generic virtual methods are not supported in", g.m->key);
    uint32_t d = g.stack.count - argc;
    if (constrained && target->isStatic)
    {
        Type* holder = constrained->kind == kPrim ? holderOf(constrained->prim) : constrained;
        target = findInterfaceImpl(holder, target);
        isVirt = false;
    }
    else if (constrained)
    {
        if (isRef(constrained))
        {
            lwz(g, 3, (int32_t)slotAt(g, d));
            put(g, iD(opLwz, 3, 3, 0));
            stw(g, 3, (int32_t)slotAt(g, d));
            g.stack[d] = SType{skRef, constrained};
        }
        else
        {
            Type* holder = constrained->kind == kPrim ? holderOf(constrained->prim) : constrained;
            Method* impl = target->owner->isInterface ? findInterfaceImpl(holder, target) : target->isVirtual ? findVirtualImpl(holder, target) : target;
            if (impl->owner != holder)
            {
                g.c->instantiate(holder);
                loadAddr(g, 3, g.c->rtOf(holder));
                lwz(g, 4, (int32_t)slotAt(g, d));
                li32(g, 5, (int32_t)valueSize(constrained));
                callAbs(g, g.c->rt.box);
                stw(g, 3, (int32_t)slotAt(g, d));
                g.stack[d] = SType{skRef, g.c->w->object};
            }
            target = impl;
            isVirt = false;
        }
    }
    bool isDelegateInvoke = !isNew && sameText(target->name, "Invoke") && target->owner->isDelegate;
    if (isNew)
    {
        Type* owner = target->owner;
        if (owner->kind == kValue || owner->kind == kPrim)
        {
            uint32_t size = valueSize(owner);
            uint32_t tmp = temp(g, size);
            zeroMem(g, 1, (int32_t)tmp, size);
            uint32_t ptr = temp(g, 4);
            addi(g, 3, 1, (int32_t)tmp);
            stw(g, 3, (int32_t)ptr);
            ArgSrc* src = allocArray<ArgSrc>(argc + 2);
            src[0] = ArgSrc{SType{skPtr, byRefOf(owner)}, ptr, 0};
            for (uint32_t i = 0; i < argc; ++i)
                src[i + 1] = ArgSrc{g.stack[d + i], slotAt(g, d + i), target->params[i]};
            marshal(g, src, argc + 1, false, 0);
            callMethod(g, target);
            for (uint32_t i = 0; i < argc; ++i)
                pop(g);
            Type* own = primOfHolder(owner) != pNone ? primType(primOfHolder(owner)) : owner;
            push(g, stOf(own));
            copyMem(g, 1, (int32_t)slotAt(g, d), 1, (int32_t)tmp, size);
            return;
        }
        g.c->instantiate(owner);
        requireLayout(owner);
        uint32_t obj = temp(g, 4);
        li32(g, 3, (int32_t)owner->size);
        loadAddr(g, 4, g.c->rtOf(owner));
        callAbs(g, g.c->rt.newObj);
        stw(g, 3, (int32_t)obj);
        if (!owner->isObject)
        {
            ArgSrc* src = allocArray<ArgSrc>(argc + 2);
            src[0] = ArgSrc{SType{skRef, owner}, obj, 0};
            for (uint32_t i = 0; i < argc; ++i)
                src[i + 1] = ArgSrc{g.stack[d + i], slotAt(g, d + i), target->params[i]};
            marshal(g, src, argc + 1, false, 0);
            callMethod(g, target);
        }
        for (uint32_t i = 0; i < argc; ++i)
            pop(g);
        push(g, SType{skRef, owner});
        lwz(g, 3, (int32_t)obj);
        stw(g, 3, (int32_t)slotAt(g, d));
        return;
    }
    bool hidden = target->ret->kind == kValue && valueSize(target->ret) > 8;
    uint32_t retTemp = hidden ? temp(g, valueSize(target->ret)) : 0;
    ArgSrc* src = allocArray<ArgSrc>(argc + 1);
    uint32_t skip = target->isStatic ? 0 : 1;
    for (uint32_t i = 0; i < argc; ++i)
    {
        Type* declared = i < skip ? 0 : target->params[i - skip];
        src[i] = ArgSrc{g.stack[d + i], slotAt(g, d + i), declared};
    }
    uint32_t thisReg = hidden ? 4 : 3;
    if (target->owner->isInterface && !target->isStatic && !isDelegateInvoke)
    {
        lwz(g, 3, (int32_t)slotAt(g, d));
        nullCheck(g, 3);
        loadAddr(g, 4, g.c->rtOf(target->owner));
        callAbs(g, g.c->rt.iface);
        uint32_t islot = interfaceSlot(target);
        g.c->wantIface(target->owner, islot);
        uint32_t tab = temp(g, 4);
        stw(g, 3, (int32_t)tab);
        marshal(g, src, argc, hidden, retTemp);
        lwz(g, 12, (int32_t)tab);
        put(g, iD(opLwz, 12, 12, (int32_t)(islot * 4)));
        callCtr(g, 12);
    }
    else if (isVirt && target->isVirtual && !isDelegateInvoke)
    {
        lwz(g, 3, (int32_t)slotAt(g, d));
        nullCheck(g, 3);
        int slot = slotOf(target->owner, target);
        g.c->wantSlot(target->owner, slot);
        marshal(g, src, argc, hidden, retTemp);
        put(g, iD(opLwz, 12, thisReg, 0));
        put(g, iD(opLwz, 12, 12, 12));
        put(g, iD(opLwz, 12, 12, slot * 4));
        callCtr(g, 12);
    }
    else
    {
        if (isVirt || isDelegateInvoke)
        {
            lwz(g, 3, (int32_t)slotAt(g, d));
            nullCheck(g, 3);
        }
        bool native = target->cafeEntry && !(target->known && target->known->addr && (target->known->flags & mmCode));
        if (native)
            callAbs(g, g.c->rt.gcEnter);
        marshal(g, src, argc, hidden, retTemp);
        callMethod(g, target);
        if (native)
        {
            for (uint32_t i = 0; i < argc; ++i)
                pop(g);
            storeResult(g, target->ret, d, hidden, retTemp);
            callAbs(g, g.c->rt.gcLeave);
            return;
        }
    }
    (void)callVia;
    for (uint32_t i = 0; i < argc; ++i)
        pop(g);
    storeResult(g, target->ret, d, hidden, retTemp);
}

void emitDelegateInvoke(G& g)
{
    Method* m = g.m;
    Compiler& c = *g.c;
    g.emit = true;
    g.argCount = m->paramCount + 1;
    g.argTypes = allocArray<Type*>(g.argCount + 1);
    g.argOff = allocArray<uint32_t>(g.argCount + 1);
    g.argTypes[0] = m->owner;
    for (uint32_t i = 0; i < m->paramCount; ++i)
        g.argTypes[i + 1] = m->params[i];
    g.retType = m->ret;
    g.hiddenRet = m->ret->kind == kValue && valueSize(m->ret) > 8;
    uint32_t off = 8 + 64;
    off = (off + 7) & ~7u;
    for (uint32_t i = 0; i < g.argCount; ++i)
    {
        uint32_t size = valueSize(g.argTypes[i]);
        size = size < 4 ? 4 : (size + 7) & ~7u;
        off = (off + 7) & ~7u;
        g.argOff[i] = off;
        off += size;
    }
    g.retPtrSlot = off;
    off += 8;
    g.scratch = off;
    off += 16;
    uint32_t retSize = m->ret->kind == kPrim && m->ret->prim == pVoid ? 8 : (valueSize(m->ret) + 7) & ~7u;
    uint32_t result = off;
    off += retSize < 8 ? 8 : retSize;
    uint32_t loopIndex = off;
    off += 8;
    g.tempBase = off;
    g.tempMax = 8 * 4 + 8 * 8 + 16;
    off += g.tempMax;
    g.frameSize = (off + 15) & ~15u;
    g.outArea = 64;
    g.words.clear();
    g.fixes.clear();
    g.labelPos.clear();
    g.labelFixes.clear();
    g.stack.clear();
    g.epilogue = newLabel(g);
    put(g, iD(opStwu, 1, 1, -(int32_t)g.frameSize));
    put(g, 0x7C0802A6u);
    stw(g, 0, (int32_t)g.frameSize + 4);
    g.tempUsed = 0;
    uint32_t save = temp(g, 8 * 4 + 8 * 8);
    for (uint32_t r = 3; r <= 10; ++r)
        stw(g, r, (int32_t)(save + (r - 3) * 4));
    for (uint32_t f = 1; f <= 8; ++f)
        put(g, iD(opStfd, f, 1, (int32_t)(save + 32 + (f - 1) * 8)));
    {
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
            if (s.k == skI8)
            {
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
            }
            else if (s.k == skR4 || s.k == skR8)
            {
                if (fr <= 8)
                    put(g, iD(opLfd, 1, 1, (int32_t)(save + 32 + (fr++ - 1) * 8)));
                else
                {
                    if (s.k == skR8)
                        stackAt = (stackAt + 7) & ~7u;
                    put(g, iD(s.k == skR4 ? opLfs : opLfd, 1, 1, (int32_t)(g.frameSize + stackAt)));
                    stackAt += s.k == skR4 ? 4 : 8;
                }
                put(g, iD(s.k == skR4 ? opStfs : opStfd, 1, 1, (int32_t)home));
            }
            else if (s.k == skVal)
            {
                if (gr <= 10)
                    lwz(g, 11, (int32_t)(save + (gr++ - 3) * 4));
                else
                {
                    lwz(g, 11, (int32_t)(g.frameSize + stackAt));
                    stackAt += 4;
                }
                copyMem(g, 1, (int32_t)home, 11, 0, valueSize(t));
            }
            else
            {
                if (gr <= 10)
                    lwz(g, 0, (int32_t)(save + (gr++ - 3) * 4));
                else
                {
                    lwz(g, 0, (int32_t)(g.frameSize + stackAt));
                    stackAt += 4;
                }
                stw(g, 0, (int32_t)home);
            }
        }
    }
    bool hasRet = !(m->ret->kind == kPrim && m->ret->prim == pVoid);
    ArgSrc* src = allocArray<ArgSrc>(g.argCount + 1);
    for (uint32_t i = 0; i < g.argCount; ++i)
        src[i] = ArgSrc{stOf(g.argTypes[i]), g.argOff[i], i == 0 ? 0 : g.argTypes[i]};
    int32_t multicast = newLabel(g);
    int32_t isStatic = newLabel(g);
    int32_t done = newLabel(g);
    lwz(g, 11, (int32_t)g.argOff[0]);
    put(g, iD(opLwz, 0, 11, (int32_t)c.rt.delegateList));
    put(g, iD(opCmpi, 0, 0, 0));
    branchIf(g, cNe, multicast);
    put(g, iD(opLwz, 12, 11, (int32_t)c.rt.delegateTarget));
    put(g, iD(opCmpi, 0, 12, 0));
    branchIf(g, cEq, isStatic);
    uint32_t targetSlot = temp(g, 4);
    stw(g, 12, (int32_t)targetSlot);
    src[0] = ArgSrc{SType{skRef, g.c->w->object}, targetSlot, 0};
    marshal(g, src, g.argCount, g.hiddenRet, result);
    lwz(g, 11, (int32_t)g.argOff[0]);
    put(g, iD(opLwz, 12, 11, (int32_t)c.rt.delegateFn));
    callCtr(g, 12);
    branch(g, done);
    placeLabel(g, isStatic);
    marshal(g, src + 1, g.argCount - 1, g.hiddenRet, result);
    lwz(g, 11, (int32_t)g.argOff[0]);
    put(g, iD(opLwz, 12, 11, (int32_t)c.rt.delegateFn));
    callCtr(g, 12);
    branch(g, done);
    placeLabel(g, multicast);
    put(g, iD(opAddi, 0, 0, 0));
    stw(g, 0, (int32_t)loopIndex);
    int32_t loop = newLabel(g);
    int32_t loopEnd = newLabel(g);
    placeLabel(g, loop);
    lwz(g, 11, (int32_t)g.argOff[0]);
    put(g, iD(opLwz, 11, 11, (int32_t)c.rt.delegateList));
    lwz(g, 4, (int32_t)loopIndex);
    put(g, iD(opLwz, 0, 11, 4));
    put(g, iX(0, 4, 0, 0));
    branchIf(g, cGe, loopEnd);
    put(g, iRlwinm(4, 4, 2, 0, 29));
    put(g, iX(11, 11, 4, 266));
    put(g, iD(opLwz, 12, 11, 8));
    uint32_t each = temp(g, 4);
    stw(g, 12, (int32_t)each);
    src[0] = ArgSrc{SType{skRef, m->owner}, each, 0};
    marshal(g, src, g.argCount, g.hiddenRet, result);
    g.fixes.push(Fix{g.words.count * 4, fxRel24, 0, m});
    put(g, 0x48000001u);
    if (hasRet && !g.hiddenRet)
    {
        SType rs = stOf(m->ret);
        if (rs.k == skR4 || rs.k == skR8)
            put(g, iD(opStfd, 1, 1, (int32_t)result));
        else
        {
            stw(g, 3, (int32_t)result);
            stw(g, 4, (int32_t)result + 4);
        }
    }
    lwz(g, 4, (int32_t)loopIndex);
    addi(g, 4, 4, 1);
    stw(g, 4, (int32_t)loopIndex);
    gcPoll(g);
    branch(g, loop);
    placeLabel(g, loopEnd);
    if (hasRet && !g.hiddenRet)
    {
        SType rs = stOf(m->ret);
        if (rs.k == skR4 || rs.k == skR8)
            put(g, iD(opLfd, 1, 1, (int32_t)result));
        else
        {
            lwz(g, 3, (int32_t)result);
            lwz(g, 4, (int32_t)result + 4);
        }
    }
    placeLabel(g, done);
    if (g.hiddenRet)
    {
        lwz(g, 11, (int32_t)g.retPtrSlot);
        copyMem(g, 11, 0, 1, (int32_t)result, valueSize(m->ret));
    }
    placeLabel(g, g.epilogue);
    lwz(g, 0, (int32_t)g.frameSize + 4);
    put(g, 0x7C0803A6u);
    addi(g, 1, 1, (int32_t)g.frameSize);
    put(g, 0x4E800020u);
    for (uint32_t i = 0; i < g.labelFixes.count; ++i)
    {
        const LabelFix& f = g.labelFixes[i];
        int32_t pos = g.labelPos[(uint32_t)f.label];
        int32_t disp = (pos - (int32_t)f.at) * 4;
        g.words[f.at] = (g.words[f.at] & 0xFC000003u) | ((uint32_t)disp & 0x03FFFFFCu);
    }
    if (g.tempUsed > g.tempMax)
        fail("delegate invoke temps overflow for", m->key);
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
}

}
