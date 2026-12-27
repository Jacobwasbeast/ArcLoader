#include "c1target.h"

namespace c1
{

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
    if (uint32_t address = c.precompiled(m))
        return address;
    if (m->nativeAddr)
        return m->nativeAddr;
    c.enqueue(m);
    *viaC1 = true;
    return 0;
}

static void storeResult(G& g, Type* ret, uint32_t depth, bool hiddenRet, uint32_t retTemp)
{
    if (ret->kind == kPrim && ret->prim == pVoid)
        return;
    push(g, stOf(ret));
    if (hiddenRet)
        copyMem(g, rFrame, (int32_t)slotAt(g, depth), rFrame, (int32_t)retTemp, valueSize(ret));
    else
        g.t->storeResult(g, ret, slotAt(g, depth));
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

static void singleton(G& g, const char* yes, const char* no, const char* iface, Type* t)
{
    const char* name = implementsGeneric(t->args[0], iface) ? yes : no;
    Type* core = findCore("System.Collections.Generic", name);
    if (!core)
        fail("framework lacks", name);
    Type* inst = typeFromDef(core->asmb, core->row, t->args, t->argCount);
    g.c->instantiate(inst);
    requireLayout(inst);
    uint32_t* known = (uint32_t*)g.c->w->map.singletons.get(inst->key);
    uint32_t slot;
    if (known && *known)
        slot = *known;
    else
    {
        if (!inst->singleton)
            inst->singleton = g.c->out.dataBase + g.c->dataAlloc(g.t->pointerSize, g.t->pointerSize);
        slot = inst->singleton;
    }
    uint32_t d = g.stack.count;
    push(g, SType{skRef, inst});
    loadAddr(g, rArg0, slot);
    g.t->constant(g, rArg1, (int32_t)inst->size);
    loadAddr(g, rArg2, g.c->rtOf(inst));
    callAbs(g, helperAddr("rt_singleton"));
    storeSlotPointer(g, rArg0, d);
}

static uint32_t dataBlob(G& g, Field* f, uint32_t elemSize)
{
    if (f->blobAddr && f->blobElement == elemSize)
        return f->blobAddr;
    uint32_t size = valueSize(f->type);
    const uint8_t* raw = f->owner->asmb->rva(f->rva);
    uint32_t at = g.c->dataAlloc(size ? size : 1, 8);
    uint8_t* data = g.c->out.data.items + at;
    for (uint32_t i = 0; i + elemSize <= size; i += elemSize)
        for (uint32_t b = 0; b < elemSize; ++b)
            data[i + b] = raw[g.t->bigEndian ? i + elemSize - 1 - b : i + b];
    f->blobAddr = g.c->out.dataBase + at;
    f->blobElement = elemSize;
    return f->blobAddr;
}

static void blobInit(G& g, Field* f, Type* elem, uint32_t arrDepth, bool md)
{
    if (!f || !f->rva)
        fail("InitializeArray without field data in", g.m->key);
    uint32_t es = valueSize(elem);
    if (elem->kind != kPrim || !es)
        fail("InitializeArray on a non-primitive array in", g.m->key);
    uint32_t blob = dataBlob(g, f, es);
    loadSlotPointer(g, rArg0, arrDepth);
    if (md)
    {
        callAbs(g, helperAddr("rt_md_data"));
    }
    else
        g.t->addImm(g, rArg0, rArg0, (int32_t)g.t->arrayData);
    loadAddr(g, rArg1, blob);
    g.t->constant(g, rArg2, (int32_t)(valueSize(f->type) / es * es));
    callAbs(g, g.c->rt.memCopy);
}

static bool startsWith(const char* text, const char* start)
{
    uint32_t length = textLen(start);
    return textLen(text) >= length && sameBytes(text, start, length);
}

static bool asksForVectorHardware(Method* t, const char* owner)
{
    if (!startsWith(owner, "System.Runtime.Intrinsics") && !startsWith(owner, "System.Numerics.Vector"))
        return false;
    return sameText(t->name, "get_IsHardwareAccelerated") ||
           (sameText(t->name, "get_IsSupported") && !t->owner->argCount);
}

bool emitIntrinsic(G& g, Method* t, bool isNew)
{
    if (isNew)
        return false;
    const char* owner = fullName(t->owner);
    const char* n = t->name;
    uint32_t argc = t->paramCount + (t->isStatic ? 0 : 1);
    if (asksForVectorHardware(t, owner))
    {
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        g.t->constant(g, rArg0, 0);
        storeSlotPointer(g, rArg0, d);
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
        loadSlotPointer(g, rArg0, d);
        callAbs(g, g.c->rt.objHash);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(k, "System.Collections.Generic.EqualityComparer`1.get_Default"))
    {
        singleton(g, "GenericEqualityComparer`1", "ObjectEqualityComparer`1", "IEquatable`1", t->owner);
        return true;
    }
    if (sameText(k, "System.Collections.Generic.Comparer`1.get_Default"))
    {
        singleton(g, "GenericComparer`1", "ObjectComparer`1", "IComparable`1", t->owner);
        return true;
    }
    if (sameText(k, "System.Collections.Generic.ArraySortHelper`1.get_Default"))
    {
        singleton(g, "GenericArraySortHelper`1", "ArraySortHelper`1", "IComparable`1", t->owner);
        return true;
    }
    if (sameText(k, "System.Collections.Generic.ArraySortHelper`2.get_Default"))
    {
        singleton(g, "GenericArraySortHelper`2", "ArraySortHelper`2", "IComparable`1", t->owner);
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
            src[0] = ArgSrc{SType{skPtr, byRefOf(kt)}, temp(g, g.t->pointerSize), 0};
            g.t->addImm(g, rArg0, rFrame, (int32_t)slotAt(g, d + 1));
            g.t->storePointer(g, rArg0, (int32_t)src[0].off);
            src[1] = ArgSrc{g.stack[d + 2], slotAt(g, d + 2), kt};
            g.t->marshal(g, src, 2, false, 0);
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
            g.t->compareLongs(g, a, slotAt(g, d + 1), b, slotAt(g, d + 2), true);
        else
        {
            loadSlotPointer(g, rArg0, d + 1);
            loadSlotPointer(g, rArg1, d + 2);
            g.t->compareInts(g, rArg0, rArg1, true);
        }
        push(g, SType{skI4, primType(pI4)});
        g.t->boolResult(g, cEq, slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Collections.Generic.EqualityComparer`1.GetHashCode") && argc == 2)
    {
        Type* kt = t->owner->args[0];
        if (kt->kind != kPrim || !(kt->prim == pI4 || kt->prim == pU4 || kt->prim == pI8 || kt->prim == pU8 || kt->prim == pChar))
            return false;
        pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        g.t->hashPrimitive(g, kt->prim, slotAt(g, d + 1), slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Object.GetType"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skRef, g.c->w->object});
        loadSlotPointer(g, rArg0, d);
        nullCheck(g, rArg0);
        g.t->loadPointer(g, rArg0, 0, rArg0);
        callAbs(g, g.c->rt.typeFor);
        storeSlotPointer(g, rArg0, d);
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
            g.t->storePrimitive(g, primType(pR4), a.k, slotAt(g, d), rFrame, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.String.get_Chars"))
    {
        SType i = pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pChar)});
        loadSlotPointer(g, rBase, d);
        nullCheck(g, rBase);
        loadSlotLow(g, rArg1, d + 1, i.k);
        g.t->loadInt(g, rTemp, (int32_t)g.c->rt.stringLength, rBase);
        g.t->compareInts(g, rArg1, rTemp, true);
        throwIf(g, cGeU, 1);
        g.t->loadChar(g, g.c->rt.stringChars);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (argc == 1 && topAt(g, 0).k == skVal)
        return false;
    if (sameText(k, "System.Math.Abs") || sameText(k, "System.MathF.Abs"))
    {
        g.t->absolute(g, topAt(g, 0).k, slotAt(g, g.stack.count - 1));
        return true;
    }
    if (sameText(k, "System.Math.Sqrt") || sameText(k, "System.MathF.Sqrt") || sameText(k, "System.Math.Floor") || sameText(k, "System.MathF.Floor") || sameText(k, "System.Math.Ceiling"))
    {
        bool single = owner[11] == 'F';
        const char* fn = n[0] == 'S' ? (single ? "sqrtf" : "sqrt") : n[0] == 'F' ? (single ? "rt_floorf" : "rt_floor") : "rt_ceil";
        uint32_t d = g.stack.count - 1;
        SK kind = single ? skR4 : skR8;
        g.t->loadFloat(g, g.stack[d].k, slotAt(g, d), 1, kind);
        pop(g);
        callAbs(g, helperAddr(fn));
        push(g, SType{kind, primType(single ? pR4 : pR8)});
        g.t->storeFloat(g, kind, 1, slotAt(g, d));
        return true;
    }
    if (sameText(k, "System.Type.GetTypeFromHandle"))
    {
        SType h = pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skRef, h.t});
        loadSlotPointer(g, rArg0, d);
        callAbs(g, g.c->rt.typeFor);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(k, "System.Type.get_IsValueType"))
    {
        SType a = pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        if (a.t && a.t->kind != kClass)
        {
            g.t->constant(g, rArg0, isValueType(a.t) ? 1 : 0);
            storeSlotPointer(g, rArg0, d);
            return true;
        }
        loadSlotPointer(g, rArg0, d);
        callAbs(g, helperAddr("k_type_is_value"));
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(k, "System.Type.op_Equality") || sameText(k, "System.Type.op_Inequality"))
    {
        pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        loadSlotPointer(g, rArg0, d);
        loadSlotPointer(g, rArg1, d + 1);
        g.t->comparePointers(g, rArg0, rArg1);
        g.t->boolResult(g, n[3] == 'E' ? cEq : cNe, slotAt(g, d));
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
        g.t->constant(g, rArg0, hasRefsType(t->margs[0]) ? 1 : 0);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.IsBitwiseEquatable"))
    {
        Type* bt = t->margs[0];
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        g.t->constant(g, rArg0, bt->kind == kPrim && bt->prim != pR4 && bt->prim != pR8 ? 1 : 0);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(k, "System.Runtime.CompilerServices.RuntimeHelpers.IsKnownConstant"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        g.t->constant(g, rArg0, 0);
        storeSlotPointer(g, rArg0, d);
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
        uint32_t blob = dataBlob(g, f.field, es);
        uint32_t d = g.stack.count;
        push(g, SType{skVal, span});
        uint32_t s = slotAt(g, d);
        zeroMem(g, rFrame, (int32_t)s, valueSize(span));
        loadAddr(g, rArg0, blob);
        g.t->storePointer(g, rArg0, (int32_t)(s + ref->offset));
        g.t->constant(g, rArg0, (int32_t)(size / es));
        g.t->storeInt(g, rArg0, (int32_t)(s + len->offset));
        return true;
    }
    if (sameText(k, "System.Activator.CreateInstance") && t->margCount == 1 && argc == 0)
    {
        Type* made = t->margs[0];
        uint32_t d = g.stack.count;
        if (made->kind == kPrim || made->kind == kValue)
        {
            push(g, stOf(made));
            zeroMem(g, rFrame, (int32_t)slotAt(g, d), stSize(stOf(made)));
            return true;
        }
        Method* ctor = made->kind == kClass ? findMethodByName(made, ".ctor", 0) : 0;
        if (!ctor)
        {
            Text what;
            what.add("creating ");
            what.add(made->kind == kClass ? fullName(made) : "an array");
            what.add(" without a constructor");
            push(g, SType{skRef, made});
            loadAddr(g, rArg0, g.c->dataText(what.intern()));
            callAbs(g, g.c->rt.stubFail);
            storeSlotPointer(g, rArg0, d);
            return true;
        }
        g.c->instantiate(made);
        requireLayout(made);
        push(g, SType{skRef, made});
        g.t->constant(g, rArg0, (int32_t)made->size);
        loadAddr(g, rArg1, g.c->rtOf(made));
        callAbs(g, g.c->rt.newObj);
        storeSlotPointer(g, rArg0, d);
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
        g.t->constant(g, rArg0, (int32_t)made->size);
        loadAddr(g, rArg1, g.c->rtOf(made));
        callAbs(g, g.c->rt.newObj);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(k, "System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference") && t->margCount == 1)
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skPtr, byRefOf(t->margs[0])});
        loadSlotPointer(g, rArg0, d);
        g.t->addImm(g, rArg0, rArg0, (int32_t)g.t->arrayData);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(k, "System.Array.Copy") && (argc == 5 || argc == 3))
    {
        for (uint32_t i = 0; i < argc; ++i)
            pop(g);
        uint32_t d = g.stack.count;
        if (argc == 5)
        {
            loadSlotPointer(g, rArg0, d);
            loadSlotInt(g, rArg1, d + 1);
            loadSlotPointer(g, rArg2, d + 2);
            loadSlotInt(g, rArg3, d + 3);
            loadSlotInt(g, rArg4, d + 4);
            callAbs(g, g.c->rt.arrayCopy);
        }
        else
        {
            loadSlotPointer(g, rArg0, d);
            g.t->constant(g, rArg1, 0);
            loadSlotPointer(g, rArg2, d + 1);
            g.t->constant(g, rArg3, 0);
            loadSlotInt(g, rArg4, d + 2);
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
        loadSlotPointer(g, rArg0, d);
        loadSlotPointer(g, rArg1, d + 1);
        loadSlotPointer(g, rArg2, d + 2);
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
        g.t->scalePointer(g, valueSize(first), b.k, slotAt(g, d), slotAt(g, d + 1), n[0] == 'S');
        return true;
    }
    if (sameText(n, "AddByteOffset") || sameText(n, "SubtractByteOffset"))
    {
        SType b = pop(g);
        SType a = pop(g);
        uint32_t d = g.stack.count;
        push(g, a);
        g.t->scalePointer(g, 1, b.k, slotAt(g, d), slotAt(g, d + 1), n[0] == 'S');
        return true;
    }
    if (sameText(n, "ByteOffset"))
    {
        pop(g);
        pop(g);
        uint32_t d = g.stack.count;
        push(g, nativeSt(pI));
        loadSlotPointer(g, rArg0, d);
        loadSlotPointer(g, rArg1, d + 1);
        g.t->subtractPointers(g);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(n, "NullRef"))
    {
        uint32_t d = g.stack.count;
        push(g, SType{skPtr, t->ret});
        g.t->constant(g, rArg0, 0);
        storeSlotPointer(g, rArg0, d);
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
        loadSlotPointer(g, rArg0, d);
        if (unary)
            g.t->compareNull(g, rArg0);
        else
        {
            loadSlotPointer(g, rArg1, d + 1);
            g.t->comparePointers(g, rArg0, rArg1);
        }
        Cond cond = unary || n[0] == 'A' ? cEq : sameText(n, "IsAddressLessThan") ? cLtU : cGtU;
        g.t->boolResult(g, cond, slotAt(g, d));
        return true;
    }
    if (sameText(n, "SizeOf"))
    {
        uint32_t d = g.stack.count;
        push(g, SType{skI4, primType(pI4)});
        g.t->constant(g, rArg0, (int32_t)valueSize(first));
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    if (sameText(n, "ReadUnaligned") || sameText(n, "Read"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        loadSlotPointer(g, rBase, d);
        push(g, stOf(first));
        loadTyped(g, first, rBase, 0, d);
        return true;
    }
    if (sameText(n, "WriteUnaligned") || sameText(n, "Write"))
    {
        SType v = pop(g);
        SType p = pop(g);
        uint32_t d = g.stack.count;
        loadSlotPointer(g, rBase, d);
        g.stack.push(p);
        g.stack.push(v);
        storeTyped(g, first, rBase, 0, d + 1, false);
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
        loadSlotPointer(g, rArg0, d);
        if (copy)
        {
            loadSlotPointer(g, rArg1, d + 1);
            loadSlotPointer(g, rArg2, d + 2);
            callAbs(g, g.c->rt.memCopy);
        }
        else
        {
            loadSlotPointer(g, rArg1, d + 1);
            g.t->narrow(g, pU1, rArg1);
            loadSlotPointer(g, rArg2, d + 2);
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
            g.t->constant(g, rArg0, 2);
            callAbs(g, g.c->rt.throwKind);
            if (stSize(stOf(to)) > stSize(v))
                zeroMem(g, rFrame, (int32_t)slotAt(g, d), stSize(stOf(to)));
            return true;
        }
        if (v.k == skR8 && first->kind == kPrim && first->prim == pR4)
            g.t->storePrimitive(g, first, v.k, slotAt(g, d), rFrame, (int32_t)slotAt(g, d));
        return true;
    }
    if (sameText(n, "Unbox"))
    {
        pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skPtr, t->ret});
        loadSlotPointer(g, rArg0, d);
        g.t->addImm(g, rArg0, rArg0, 8);
        storeSlotPointer(g, rArg0, d);
        return true;
    }
    return false;
}

static bool interlocked(G& g, Method* t, uint32_t argc)
{
    if (sameText(t->name, "MemoryBarrier") || sameText(t->name, "MemoryBarrierProcessWide"))
    {
        g.t->fence(g, fnFull);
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
    if (vs.k == skR4 || vs.k == skR8)
        return false;
    const char* width = vs.k == skI8 ? "64" : vs.k == skRef || vs.k == skPtr ? "p" : 0;
    bool swaps = sameText(fn, "cas") || sameText(fn, "xchg");
    if (vs.k == skI4)
        width = valueSize(vt) == 4 ? "32" : !swaps ? 0 : valueSize(vt) == 2 ? "16" : "8";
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
    g.t->marshal(g, src, argc, false, 0);
    callAbs(g, addr);
    for (uint32_t i = 0; i < argc; ++i)
        pop(g);
    if (t->ret->kind == kPrim)
        g.t->narrow(g, t->ret->prim, rArg0);
    storeResult(g, t->ret, d, false, 0);
    return true;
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
            loadSlotLow(g, rArg3 + i, base + i, g.stack[base + i].k);
        loadAddr(g, rArg0, g.c->rtOf(arrayOf(elem)));
        g.t->constant(g, rArg1, (int32_t)es);
        g.t->constant(g, rArg2, (int32_t)rank);
        g.t->callVariadic(g, helperAddr("rt_md_new"));
        for (uint32_t i = 0; i < rank; ++i)
            pop(g);
        uint32_t d = g.stack.count;
        push(g, SType{skRef, arr});
        storeSlotPointer(g, rArg0, d);
        return;
    }
    bool set = sameText(target->name, "Set");
    bool get = sameText(target->name, "Get");
    uint32_t base = g.stack.count - rank - (set ? 1 : 0) - 1;
    loadSlotPointer(g, rArg0, base);
    g.t->constant(g, rArg1, (int32_t)es);
    g.t->constant(g, rArg2, (int32_t)rank);
    for (uint32_t i = 0; i < rank; ++i)
        loadSlotLow(g, rArg3 + i, base + 1 + i, g.stack[base + 1 + i].k);
    g.t->callVariadic(g, helperAddr("rt_md_addr"));
    g.t->move(g, rBase, rArg0);
    if (set)
    {
        storeTyped(g, elem, rBase, 0, base + 1 + rank, false);
        if (isRef(elem))
        {
            g.t->move(g, rArg0, rBase);
            callAbs(g, g.c->rt.wbAny);
        }
        else if (elem->kind == kValue && containsRefs(elem))
        {
            g.t->move(g, rArg0, rBase);
            g.t->constant(g, rArg1, (int32_t)es);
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
        loadTyped(g, elem, rBase, 0, d);
        return;
    }
    push(g, SType{skPtr, byRefOf(elem)});
    storeSlotPointer(g, rBase, d);
}

void emitCall(G& g, Method* target, bool isNew, bool isVirt)
{
    Type* constrained = g.constrained;
    g.constrained = 0;
    const uint32_t made = isNew && target->isStatic ? 1 : 0;
    uint32_t argc = target->paramCount + (target->isStatic || isNew ? 0 : 1) - made;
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
        g.t->constant(g, rArg0, (int32_t)target->owner->size);
        loadAddr(g, rArg1, g.c->rtOf(target->owner));
        callAbs(g, g.c->rt.newObj);
        loadSlotPointer(g, rArg1, d);
        g.t->storePointer(g, rArg1, (int32_t)g.c->rt.delegateTarget, rArg0);
        loadSlotPointer(g, rArg1, d + 1);
        g.t->storePointer(g, rArg1, (int32_t)g.c->rt.delegateFn, rArg0);
        push(g, SType{skRef, target->owner});
        storeSlotPointer(g, rArg0, d);
        return;
    }
    if (isNew && target->owner->isString)
    {
        Method* ctor = stringCtor(target);
        uint32_t d = g.stack.count - argc;
        ArgSrc* src = scratchArray<ArgSrc>(argc + 1);
        for (uint32_t i = 0; i < argc; ++i)
            src[i] = ArgSrc{g.stack[d + i], slotAt(g, d + i), ctor->params[i]};
        g.t->marshal(g, src, argc, false, 0);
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
    if (constrained && target->isStatic && target->owner->isInterface)
    {
        Type* holder = constrained->kind == kPrim ? holderOf(constrained->prim) : constrained;
        target = findInterfaceImpl(holder, target);
        isVirt = false;
    }
    else if (constrained)
    {
        if (isRef(constrained))
        {
            loadSlotPointer(g, rArg0, d);
            g.t->loadPointer(g, rArg0, 0, rArg0);
            storeSlotPointer(g, rArg0, d);
            g.stack[d] = SType{skRef, constrained};
        }
        else
        {
            Type* holder = constrained->kind == kPrim ? holderOf(constrained->prim) : constrained;
            Method* impl = target->owner->isInterface ? findInterfaceImpl(holder, target) : target->isVirtual ? findVirtualImpl(holder, target) : target;
            if (impl->owner != holder)
            {
                g.c->instantiate(holder);
                loadAddr(g, rArg0, g.c->rtOf(holder));
                loadSlotPointer(g, rArg1, d);
                g.t->constant(g, rArg2, (int32_t)valueSize(constrained));
                callAbs(g, g.c->rt.box);
                storeSlotPointer(g, rArg0, d);
                g.stack[d] = SType{skRef, g.c->w->object};
            }
            target = impl;
            isVirt = false;
        }
    }
    bool isDelegateInvoke = !isNew && sameText(target->name, "Invoke") && target->owner->isDelegate;
    if (isNew)
    {
        Type* owner = made ? target->params[0]->elem : target->owner;
        if (owner->kind == kValue || owner->kind == kPrim)
        {
            uint32_t size = valueSize(owner);
            uint32_t tmp = temp(g, size);
            zeroMem(g, rFrame, (int32_t)tmp, size);
            uint32_t ptr = temp(g, g.t->pointerSize);
            g.t->addImm(g, rArg0, rFrame, (int32_t)tmp);
            g.t->storePointer(g, rArg0, (int32_t)ptr);
            ArgSrc* src = scratchArray<ArgSrc>(argc + 2);
            src[0] = ArgSrc{SType{skPtr, byRefOf(owner)}, ptr, 0};
            for (uint32_t i = 0; i < argc; ++i)
                src[i + 1] = ArgSrc{g.stack[d + i], slotAt(g, d + i), target->params[i + made]};
            g.t->marshal(g, src, argc + 1, false, 0);
            callMethod(g, target);
            for (uint32_t i = 0; i < argc; ++i)
                pop(g);
            Type* own = primOfHolder(owner) != pNone ? primType(primOfHolder(owner)) : owner;
            push(g, stOf(own));
            copyMem(g, rFrame, (int32_t)slotAt(g, d), rFrame, (int32_t)tmp, size);
            return;
        }
        g.c->instantiate(owner);
        requireLayout(owner);
        uint32_t obj = temp(g, g.t->pointerSize);
        g.t->constant(g, rArg0, (int32_t)owner->size);
        loadAddr(g, rArg1, g.c->rtOf(owner));
        callAbs(g, g.c->rt.newObj);
        g.t->storePointer(g, rArg0, (int32_t)obj);
        if (!owner->isObject)
        {
            ArgSrc* src = scratchArray<ArgSrc>(argc + 2);
            src[0] = ArgSrc{SType{skRef, owner}, obj, 0};
            for (uint32_t i = 0; i < argc; ++i)
                src[i + 1] = ArgSrc{g.stack[d + i], slotAt(g, d + i), target->params[i]};
            g.t->marshal(g, src, argc + 1, false, 0);
            callMethod(g, target);
        }
        for (uint32_t i = 0; i < argc; ++i)
            pop(g);
        push(g, SType{skRef, owner});
        g.t->loadPointer(g, rArg0, (int32_t)obj);
        storeSlotPointer(g, rArg0, d);
        return;
    }
    bool hidden = g.t->returnsByAddress(target->ret);
    uint32_t retTemp = hidden ? temp(g, valueSize(target->ret)) : 0;
    ArgSrc* src = scratchArray<ArgSrc>(argc + 1);
    uint32_t skip = target->isStatic ? 0 : 1;
    for (uint32_t i = 0; i < argc; ++i)
    {
        Type* declared = i < skip ? 0 : target->params[i - skip];
        src[i] = ArgSrc{g.stack[d + i], slotAt(g, d + i), declared};
    }
    if (target->owner->isInterface && !target->isStatic && !isDelegateInvoke)
    {
        loadSlotPointer(g, rArg0, d);
        nullCheck(g, rArg0);
        loadAddr(g, rArg1, g.c->rtOf(target->owner));
        callAbs(g, g.c->rt.iface);
        uint32_t islot = interfaceSlot(target);
        g.c->wantIface(target->owner, islot);
        uint32_t tab = temp(g, g.t->pointerSize);
        g.t->storePointer(g, rArg0, (int32_t)tab);
        g.t->marshal(g, src, argc, hidden, retTemp);
        g.t->loadPointer(g, rCall, (int32_t)tab);
        g.t->loadPointer(g, rCall, (int32_t)(islot * g.t->pointerSize), rCall);
        g.t->callRegister(g, rCall);
    }
    else if (isVirt && target->isVirtual && !isDelegateInvoke)
    {
        loadSlotPointer(g, rArg0, d);
        nullCheck(g, rArg0);
        int slot = slotOf(target->owner, target);
        g.c->wantSlot(target->owner, slot);
        g.t->marshal(g, src, argc, hidden, retTemp);
        g.t->loadPointer(g, rCall, 0, g.t->thisRegister(hidden));
        g.t->loadPointer(g, rCall, (int32_t)g.t->rt.vtable, rCall);
        g.t->loadPointer(g, rCall, slot * (int32_t)g.t->pointerSize, rCall);
        g.t->callRegister(g, rCall);
    }
    else
    {
        if (isVirt || isDelegateInvoke)
        {
            loadSlotPointer(g, rArg0, d);
            nullCheck(g, rArg0);
        }
        bool native = target->nativeAddr && !(target->known && target->known->addr && (target->known->flags & mmCode));
        if (native)
            callAbs(g, g.c->rt.gcEnter);
        g.t->marshal(g, src, argc, hidden, retTemp);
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
    g.argTypes = scratchArray<Type*>(g.argCount + 1);
    g.argOff = scratchArray<uint32_t>(g.argCount + 1);
    g.argTypes[0] = m->owner;
    for (uint32_t i = 0; i < m->paramCount; ++i)
        g.argTypes[i + 1] = m->params[i];
    g.retType = m->ret;
    g.hiddenRet = g.t->returnsByAddress(m->ret);
    uint32_t off = g.t->outStart + 64 + g.t->frameSave;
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
    off += retSize < g.t->resultSize ? g.t->resultSize : retSize;
    uint32_t loopIndex = off;
    off += 8;
    g.tempBase = off;
    g.tempMax = g.t->argSave + 16;
    off += g.tempMax;
    g.frameSize = (off + 15) & ~15u;
    g.outArea = 64;
    g.words.clear();
    g.fixes.clear();
    g.labelPos.clear();
    g.labelFixes.clear();
    g.stack.clear();
    g.epilogue = newLabel(g);
    g.t->enterFrame(g, g.frameSize);
    g.tempUsed = 0;
    g.t->spillArgs(g, true);
    bool hasRet = !(m->ret->kind == kPrim && m->ret->prim == pVoid);
    ArgSrc* src = scratchArray<ArgSrc>(g.argCount + 1);
    for (uint32_t i = 0; i < g.argCount; ++i)
        src[i] = ArgSrc{stOf(g.argTypes[i]), g.argOff[i], i == 0 ? 0 : g.argTypes[i]};
    int32_t multicast = newLabel(g);
    int32_t isStatic = newLabel(g);
    int32_t done = newLabel(g);
    g.t->loadPointer(g, rBase, (int32_t)g.argOff[0]);
    g.t->loadPointer(g, rTemp, (int32_t)c.rt.delegateList, rBase);
    g.t->compareNull(g, rTemp);
    branchIf(g, cNe, multicast);
    g.t->loadPointer(g, rCall, (int32_t)c.rt.delegateTarget, rBase);
    g.t->compareNull(g, rCall);
    branchIf(g, cEq, isStatic);
    uint32_t targetSlot = temp(g, g.t->pointerSize);
    g.t->storePointer(g, rCall, (int32_t)targetSlot);
    src[0] = ArgSrc{SType{skRef, g.c->w->object}, targetSlot, 0};
    g.t->marshal(g, src, g.argCount, g.hiddenRet, result);
    g.t->loadPointer(g, rBase, (int32_t)g.argOff[0]);
    g.t->loadPointer(g, rCall, (int32_t)c.rt.delegateFn, rBase);
    g.t->callRegister(g, rCall);
    branch(g, done);
    placeLabel(g, isStatic);
    g.t->marshal(g, src + 1, g.argCount - 1, g.hiddenRet, result);
    g.t->loadPointer(g, rBase, (int32_t)g.argOff[0]);
    g.t->loadPointer(g, rCall, (int32_t)c.rt.delegateFn, rBase);
    g.t->callRegister(g, rCall);
    branch(g, done);
    placeLabel(g, multicast);
    g.t->constant(g, rTemp, 0);
    g.t->storeInt(g, rTemp, (int32_t)loopIndex);
    int32_t loop = newLabel(g);
    int32_t loopEnd = newLabel(g);
    placeLabel(g, loop);
    g.t->loadPointer(g, rBase, (int32_t)g.argOff[0]);
    g.t->loadPointer(g, rBase, (int32_t)c.rt.delegateList, rBase);
    g.t->loadInt(g, rArg1, (int32_t)loopIndex);
    g.t->loadInt(g, rTemp, (int32_t)g.t->arrayLength, rBase);
    g.t->compareInts(g, rArg1, rTemp, false);
    branchIf(g, cGe, loopEnd);
    g.t->elementAddress(g, g.t->pointerSize);
    g.t->loadPointer(g, rCall, 0, rBase);
    uint32_t each = temp(g, g.t->pointerSize);
    g.t->storePointer(g, rCall, (int32_t)each);
    src[0] = ArgSrc{SType{skRef, m->owner}, each, 0};
    g.t->marshal(g, src, g.argCount, g.hiddenRet, result);
    g.t->call(g, 0, m);
    if (hasRet && !g.hiddenRet)
        g.t->saveResult(g, m->ret, result);
    g.t->loadInt(g, rArg1, (int32_t)loopIndex);
    g.t->addImm(g, rArg1, rArg1, 1);
    g.t->storeInt(g, rArg1, (int32_t)loopIndex);
    gcPoll(g);
    branch(g, loop);
    placeLabel(g, loopEnd);
    if (hasRet && !g.hiddenRet)
        g.t->restoreResult(g, m->ret, result);
    placeLabel(g, done);
    if (g.hiddenRet)
    {
        g.t->loadPointer(g, rBase, (int32_t)g.retPtrSlot);
        copyMem(g, rBase, 0, rFrame, (int32_t)result, valueSize(m->ret));
    }
    placeLabel(g, g.epilogue);
    g.t->leaveFrame(g);
    for (uint32_t i = 0; i < g.labelFixes.count; ++i)
    {
        const LabelFix& f = g.labelFixes[i];
        int32_t pos = g.labelPos[(uint32_t)f.label];
        int32_t disp = (pos - (int32_t)f.at) * 4;
        g.words[f.at] = g.t->patchJump(g.words[f.at], disp);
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
