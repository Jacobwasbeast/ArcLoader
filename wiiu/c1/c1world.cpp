#include "c1target.h"

namespace c1
{

World* gWorld;

static const char* const kPrimKeys[pNone] = {"void", "bool", "char", "i1", "u1", "i2", "u2", "i4", "u4", "i8", "u8", "r4", "r8", "ni", "nu"};
static const char* const kSystemNames[pNone] = {"Void", "Boolean", "Char", "SByte", "Byte", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64", "Single", "Double", "IntPtr", "UIntPtr"};

struct IndexEntry
{
    Assembly* asmb;
    uint32_t row;
};

static Type* newType(TKind kind, const char* key)
{
    Type* t = (Type*)alloc(sizeof(Type));
    zeroBytes(t, sizeof(Type));
    t->kind = kind;
    t->prim = pNone;
    t->key = key;
    t->rtData = -1;
    t->vtData = -1;
    gWorld->typeByKey.put(key, t);
    return t;
}

Type* primType(Prim p)
{
    Type*& t = gWorld->prims[p];
    if (!t)
    {
        t = newType(kPrim, kPrimKeys[p]);
        t->prim = p;
    }
    return t;
}

uint32_t primSize(Prim p)
{
    switch (p)
    {
        case pVoid: return 0;
        case pBool: case pI1: case pU1: return 1;
        case pChar: case pI2: case pU2: return 2;
        case pI8: case pU8: case pR8: return 8;
        case pI: case pU: return gWorld->target->pointerSize;
        default: return 4;
    }
}

static int systemPrim(const char* ns, const char* name)
{
    if (!sameText(ns, "System"))
        return -1;
    for (int i = 0; i < pNone; ++i)
        if (sameText(name, kSystemNames[i]))
            return i;
    return -1;
}

static const char* defFullName(Assembly* a, uint32_t row, char sep)
{
    Text out;
    uint32_t outer = a->enclosingType(row);
    if (outer)
    {
        out.add(defFullName(a, outer, sep));
        out.addChar(sep);
        out.add(a->str(a->col(tTypeDef, row, 1)));
        return out.intern();
    }
    const char* ns = a->str(a->col(tTypeDef, row, 2));
    if (*ns)
    {
        out.add(ns);
        out.addChar('.');
    }
    out.add(a->str(a->col(tTypeDef, row, 1)));
    return out.intern();
}

static void baseName(Assembly* a, uint32_t row, const char** ns, const char** name)
{
    uint32_t ext = a->col(tTypeDef, row, 3);
    *ns = "";
    *name = "";
    if (!ext)
        return;
    uint32_t tag = ext & 3, index = ext >> 2;
    if (tag == 0)
    {
        *ns = a->str(a->col(tTypeDef, index, 2));
        *name = a->str(a->col(tTypeDef, index, 1));
    }
    else if (tag == 1)
    {
        *ns = a->str(a->col(tTypeRef, index, 2));
        *name = a->str(a->col(tTypeRef, index, 1));
    }
}

static bool trySwapped(Assembly*& a, uint32_t& row)
{
    if (a->isGame)
        return false;
    uint32_t outer = a->enclosingType(row);
    if (outer)
    {
        Assembly* sa = a;
        if (!trySwapped(sa, outer))
            return false;
        uint32_t nested = sa->findNested(outer, a->str(a->col(tTypeDef, row, 1)));
        if (!nested)
            return false;
        a = sa;
        row = nested;
        return true;
    }
    uint32_t* token = (uint32_t*)gWorld->map.swaps.get(defFullName(a, row, '+'));
    if (!token)
        return false;
    a = gWorld->game;
    row = *token & 0xFFFFFF;
    return true;
}

static Type* defType(Assembly* a, uint32_t row, Type** args, uint32_t argCount)
{
    trySwapped(a, row);
    Text key;
    key.add(a->id);
    key.addHex(0x02000000 | row, 0);
    bool open = false;
    if (argCount)
    {
        key.addChar('<');
        for (uint32_t i = 0; i < argCount; ++i)
        {
            if (i)
                key.addChar(',');
            key.add(args[i]->key);
            if (args[i]->kind == kVar || args[i]->kind == kMVar)
                open = true;
        }
        key.addChar('>');
    }
    if (open)
    {
        Text o;
        o.add("open:");
        o.add(key.data);
        key = o;
    }
    Type* found = (Type*)gWorld->typeByKey.get(key.data);
    if (found)
        return found;
    const char* bns;
    const char* bname;
    baseName(a, row, &bns, &bname);
    bool isSystemEnum = sameText(a->str(a->col(tTypeDef, row, 2)), "System") && sameText(a->str(a->col(tTypeDef, row, 1)), "Enum");
    bool isValue = (sameText(bname, "ValueType") && !isSystemEnum) || sameText(bname, "Enum");
    Type* t = newType(isValue ? kValue : kClass, key.intern());
    t->asmb = a;
    t->row = row;
    if (argCount)
    {
        t->args = allocArray<Type*>(argCount);
        for (uint32_t i = 0; i < argCount; ++i)
            t->args[i] = args[i];
    }
    t->argCount = argCount;
    t->name = a->str(a->col(tTypeDef, row, 1));
    t->ns = a->str(a->col(tTypeDef, row, 2));
    if (a->enclosingType(row))
        t->ns = "";
    t->fullName = defFullName(a, row, '+');
    uint32_t flags = a->col(tTypeDef, row, 0);
    t->isInterface = (flags & 0x20) != 0;
    t->isAbstract = (flags & 0x80) != 0;
    t->isDelegate = sameText(bname, "MulticastDelegate");
    t->isObject = sameText(t->fullName, "System.Object");
    t->isString = sameText(t->fullName, "System.String");
    for (uint32_t m = a->typeMethodStart(row); m < a->typeMethodEnd(row); ++m)
        if (sameText(a->str(a->col(tMethodDef, m, 3)), ".cctor"))
            t->hasCctor = true;
    if (!open)
        t->known = (const MapType*)gWorld->map.types.get(t->key);
    return t;
}

Type* enumUnderlying(Assembly* a, uint32_t row)
{
    for (uint32_t f = a->typeFieldStart(row); f < a->typeFieldEnd(row); ++f)
    {
        uint32_t flags = a->col(tField, f, 0);
        if (flags & 0x10)
            continue;
        Blob b = a->blob(a->col(tField, f, 2));
        SigReader r{b.at, b.at + b.size};
        if (r.byte() != 0x06)
            fail("bad field signature in enum", a->str(a->col(tTypeDef, row, 1)));
        return typeFromSig(r, a, 0);
    }
    fail("enum without a value field:", a->str(a->col(tTypeDef, row, 1)));
}

static bool isEnumDef(Assembly* a, uint32_t row)
{
    const char* ns;
    const char* name;
    baseName(a, row, &ns, &name);
    return sameText(ns, "System") && sameText(name, "Enum");
}

Type* typeFromDef(Assembly* a, uint32_t row, Type** args, uint32_t argCount)
{
    if (!argCount && !a->enclosingType(row))
    {
        int prim = systemPrim(a->str(a->col(tTypeDef, row, 2)), a->str(a->col(tTypeDef, row, 1)));
        if (prim >= 0)
            return primType((Prim)prim);
    }
    Assembly* sa = a;
    uint32_t srow = row;
    trySwapped(sa, srow);
    if (isEnumDef(sa, srow))
        return enumUnderlying(sa, srow);
    return defType(a, row, args, argCount);
}

Type* findCore(const char* ns, const char* name)
{
    Text key;
    key.add(ns);
    key.addChar('.');
    key.add(name);
    uint32_t* swapped = (uint32_t*)gWorld->map.swaps.get(key.data);
    if (swapped)
        return defType(gWorld->game, *swapped & 0xFFFFFF, 0, 0);
    IndexEntry* e = (IndexEntry*)gWorld->index.get(key.data);
    if (!e)
        return 0;
    return defType(e->asmb, e->row, 0, 0);
}

Type* findGeneric(const char* ns, const char* name, Type** args, uint32_t argCount)
{
    Text key;
    key.add(ns);
    key.addChar('.');
    key.add(name);
    IndexEntry* e = (IndexEntry*)gWorld->index.get(key.data);
    if (!e)
        fail("type not found in the game or the framework:", key.intern());
    return typeFromDef(e->asmb, e->row, args, argCount);
}

static Type* resolveNamed(const char* ns, const char* name)
{
    int prim = systemPrim(ns, name);
    if (prim >= 0)
        return primType((Prim)prim);
    Text key;
    key.add(ns);
    key.addChar('.');
    key.add(name);
    uint32_t* swapped = (uint32_t*)gWorld->map.swaps.get(key.data);
    if (swapped)
    {
        uint32_t row = *swapped & 0xFFFFFF;
        if (isEnumDef(gWorld->game, row))
            return enumUnderlying(gWorld->game, row);
        return defType(gWorld->game, row, 0, 0);
    }
    IndexEntry* e = (IndexEntry*)gWorld->index.get(key.data);
    if (!e)
        fail("type not found in the game or the framework:", key.intern());
    if (isEnumDef(e->asmb, e->row))
        return enumUnderlying(e->asmb, e->row);
    return defType(e->asmb, e->row, 0, 0);
}

static Assembly* modAssembly(const char* name)
{
    for (uint32_t i = 0; i < gWorld->mods.count; ++i)
        if (sameText(name, gWorld->mods[i]->assemblyName()))
            return gWorld->mods[i];
    return 0;
}

Type* typeFromRef(Assembly* a, uint32_t row)
{
    uint32_t scope = a->col(tTypeRef, row, 0);
    const char* name = a->str(a->col(tTypeRef, row, 1));
    const char* ns = a->str(a->col(tTypeRef, row, 2));
    uint32_t tag = scope & 3, index = scope >> 2;
    if (tag == 3 && index)
    {
        Type* outer = typeFromRef(a, index);
        if (outer->kind != kClass && outer->kind != kValue)
            fail("nested type reference under a non-class:", name);
        uint32_t nested = outer->asmb->findNested(outer->row, name);
        if (!nested)
            fail("nested type not found:", name);
        return typeFromDef(outer->asmb, nested, 0, 0);
    }
    if (tag == 2 && index)
    {
        Assembly* target = modAssembly(a->str(a->col(tAssemblyRef, index, 6)));
        if (target)
        {
            uint32_t def = target->findType(ns, name);
            if (!def)
                fail("type not found in its mod assembly:", name);
            return typeFromDef(target, def, 0, 0);
        }
    }
    if (tag == 0 && a->isMod)
    {
        uint32_t def = a->findType(ns, name);
        if (def)
            return typeFromDef(a, def, 0, 0);
    }
    return resolveNamed(ns, name);
}

static Type* specType(Assembly* a, uint32_t row, const GenCtx* ctx)
{
    Blob b = a->blob(a->col(tTypeSpec, row, 0));
    SigReader r{b.at, b.at + b.size};
    return typeFromSig(r, a, ctx);
}

Type* typeFromToken(Assembly* a, uint32_t token, const GenCtx* ctx)
{
    uint32_t table = token >> 24, row = token & 0xFFFFFF;
    if (table == tTypeDef)
        return typeFromDef(a, row, 0, 0);
    if (table == tTypeRef)
        return typeFromRef(a, row);
    if (table == tTypeSpec)
        return specType(a, row, ctx);
    fail("bad type token");
}

Type* arrayOf(Type* elem)
{
    Text key;
    key.add(elem->key);
    key.add("[]");
    Type* found = (Type*)gWorld->typeByKey.get(key.data);
    if (found)
        return found;
    Type* t = newType(kArray, key.intern());
    t->elem = elem;
    return t;
}

Type* mdArrayOf(Type* elem, uint32_t rank)
{
    Text key;
    key.add(elem->key);
    key.addChar('[');
    key.addU32(rank);
    key.addChar(']');
    Type* found = (Type*)gWorld->typeByKey.get(key.data);
    if (found)
        return found;
    Type* t = newType(kMdArray, key.intern());
    t->elem = elem;
    t->rank = rank;
    return t;
}

Type* byRefOf(Type* inner)
{
    Text key;
    key.add(inner->key);
    key.addChar('&');
    Type* found = (Type*)gWorld->typeByKey.get(key.data);
    if (found)
        return found;
    Type* t = newType(kByRef, key.intern());
    t->elem = inner;
    return t;
}

static Type* varType(bool method, uint32_t index)
{
    Text key;
    key.add(method ? "!!" : "!");
    key.addU32(index);
    Type* found = (Type*)gWorld->typeByKey.get(key.data);
    if (found)
        return found;
    Type* t = newType(method ? kMVar : kVar, key.intern());
    t->varIndex = index;
    return t;
}

Type* typeFromSig(SigReader& r, Assembly* a, const GenCtx* ctx)
{
    uint8_t e = r.byte();
    switch (e)
    {
        case 0x01: return primType(pVoid);
        case 0x02: return primType(pBool);
        case 0x03: return primType(pChar);
        case 0x04: return primType(pI1);
        case 0x05: return primType(pU1);
        case 0x06: return primType(pI2);
        case 0x07: return primType(pU2);
        case 0x08: return primType(pI4);
        case 0x09: return primType(pU4);
        case 0x0A: return primType(pI8);
        case 0x0B: return primType(pU8);
        case 0x0C: return primType(pR4);
        case 0x0D: return primType(pR8);
        case 0x0E: return gWorld->string;
        case 0x0F: return byRefOf(typeFromSig(r, a, ctx));
        case 0x10: return byRefOf(typeFromSig(r, a, ctx));
        case 0x11:
        case 0x12: return typeFromToken(a, r.typeDefOrRef(), ctx);
        case 0x13:
        {
            uint32_t i = r.compressed();
            if (ctx && ctx->targs)
            {
                if (i >= ctx->targCount)
                    fail("generic type argument out of range");
                return ctx->targs[i];
            }
            return varType(false, i);
        }
        case 0x14:
        {
            Type* elem = typeFromSig(r, a, ctx);
            uint32_t rank = r.compressed();
            uint32_t sizes = r.compressed();
            for (uint32_t i = 0; i < sizes; ++i)
                r.compressed();
            uint32_t lows = r.compressed();
            for (uint32_t i = 0; i < lows; ++i)
                r.compressed();
            return mdArrayOf(elem, rank);
        }
        case 0x15:
        {
            Type* open = typeFromSig(r, a, ctx);
            uint32_t n = r.compressed();
            Type* args[32];
            if (n > 32)
                fail("too many generic arguments");
            for (uint32_t i = 0; i < n; ++i)
                args[i] = typeFromSig(r, a, ctx);
            if (open->kind == kPrim)
                return open;
            if (open->kind != kClass && open->kind != kValue)
                fail("generic instantiation of a non-class");
            return defType(open->asmb, open->row, args, n);
        }
        case 0x16: return primType(pU);
        case 0x18: return primType(pI);
        case 0x19: return primType(pU);
        case 0x1B:
        {
            uint8_t conv = r.byte();
            uint32_t gen = (conv & 0x10) ? r.compressed() : 0;
            (void)gen;
            uint32_t n = r.compressed();
            typeFromSig(r, a, ctx);
            for (uint32_t i = 0; i < n; ++i)
                typeFromSig(r, a, ctx);
            return primType(pU);
        }
        case 0x1C: return gWorld->object;
        case 0x1D: return arrayOf(typeFromSig(r, a, ctx));
        case 0x1E:
        {
            uint32_t i = r.compressed();
            if (ctx && ctx->margs)
            {
                if (i >= ctx->margCount)
                    fail("generic method argument out of range");
                return ctx->margs[i];
            }
            return varType(true, i);
        }
        case 0x1F:
        case 0x20:
            r.typeDefOrRef();
            return typeFromSig(r, a, ctx);
        case 0x45: return typeFromSig(r, a, ctx);
        default: failf("unsupported signature element", e);
    }
}

bool isValueType(Type* t)
{
    return t->kind == kValue || (t->kind == kPrim && t->prim != pVoid);
}

bool isRef(Type* t)
{
    return t->kind == kClass || t->kind == kArray || t->kind == kMdArray;
}

Type* baseOf(Type* t)
{
    if (t->baseDone)
        return t->base;
    t->baseDone = true;
    UnfinishedType unfinished(t);
    if (t->kind == kArray || t->kind == kMdArray)
    {
        t->base = gWorld->array;
        return t->base;
    }
    if (t->kind != kClass && t->kind != kValue)
        return 0;
    uint32_t ext = t->asmb->col(tTypeDef, t->row, 3);
    if (!ext)
        return 0;
    uint32_t tag = ext & 3, index = ext >> 2;
    uint32_t token = (tag == 0 ? (uint32_t)tTypeDef : tag == 1 ? (uint32_t)tTypeRef : (uint32_t)tTypeSpec) << 24 | index;
    GenCtx ctx{t->args, t->argCount, 0, 0};
    Type* b;
    if (tag == 0)
        b = defType(t->asmb, index, 0, 0);
    else if (tag == 1)
    {
        uint32_t scope = t->asmb->col(tTypeRef, index, 0);
        const char* ns = t->asmb->str(t->asmb->col(tTypeRef, index, 2));
        const char* name = t->asmb->str(t->asmb->col(tTypeRef, index, 1));
        if ((scope & 3) != 3 && systemPrim(ns, name) < 0)
        {
            Type* r = typeFromRef(t->asmb, index);
            b = r;
        }
        else
            b = typeFromToken(t->asmb, token, &ctx);
    }
    else
        b = typeFromToken(t->asmb, token, &ctx);
    if (b && b->kind == kPrim)
        b = 0;
    t->base = b;
    return b;
}

bool derivesFrom(Type* t, Type* base)
{
    for (Type* x = t; x; x = baseOf(x))
        if (x == base)
            return true;
    return false;
}

Type* holderOf(Prim p)
{
    return findCore("System", kSystemNames[p]);
}

Prim primOfHolder(Type* t)
{
    if (t->kind != kValue || t->argCount || !sameText(t->ns, "System"))
        return pNone;
    int p = systemPrim(t->ns, t->name);
    return p < 0 ? pNone : (Prim)p;
}

bool isDelegateType(Type* t)
{
    return t->kind == kClass && t->isDelegate;
}

static uint32_t attributeArgU32(Assembly* a, uint32_t parentCoded, const char* attrName, bool* found)
{
    *found = false;
    for (uint32_t i = 1; i <= a->rows[tCustomAttribute]; ++i)
    {
        if (a->col(tCustomAttribute, i, 0) != parentCoded)
            continue;
        uint32_t ctor = a->col(tCustomAttribute, i, 1);
        uint32_t tag = ctor & 7, index = ctor >> 3;
        const char* name = "";
        if (tag == 3)
        {
            uint32_t parent = a->col(tMemberRef, index, 0);
            if ((parent & 7) == 1)
                name = a->str(a->col(tTypeRef, parent >> 3, 1));
            else if ((parent & 7) == 0)
                name = a->str(a->col(tTypeDef, parent >> 3, 1));
        }
        else if (tag == 2)
            name = a->str(a->col(tTypeDef, a->methodOwner(index), 1));
        if (!sameText(name, attrName))
            continue;
        *found = true;
        Blob b = a->blob(a->col(tCustomAttribute, i, 2));
        if (b.size >= 6)
            return le32(b.at + 2);
        return 0;
    }
    return 0;
}

void requireFields(Type* t)
{
    if (t->fieldsDone)
        return;
    t->fieldsDone = true;
    UnfinishedType unfinished(t);
    if (t->kind != kClass && t->kind != kValue)
        return;
    Assembly* a = t->asmb;
    GenCtx ctx{t->args, t->argCount, 0, 0};
    uint32_t inlineLength = 0;
    if (t->kind == kValue)
    {
        bool found;
        uint32_t n = attributeArgU32(a, (t->row << 5) | 3, "InlineArrayAttribute", &found);
        if (found)
            inlineLength = n;
    }
    for (uint32_t f = a->typeFieldStart(t->row); f < a->typeFieldEnd(t->row); ++f)
    {
        uint32_t flags = a->col(tField, f, 0);
        if (flags & 0x40)
            continue;
        Field* fd = (Field*)alloc(sizeof(Field));
        zeroBytes(fd, sizeof(Field));
        fd->owner = t;
        fd->name = a->str(a->col(tField, f, 1));
        fd->token = 0x04000000 | f;
        fd->flags = flags;
        fd->isStatic = (flags & 0x10) != 0;
        Blob b = a->blob(a->col(tField, f, 2));
        SigReader r{b.at, b.at + b.size};
        if (r.byte() != 0x06)
            fail("bad field signature in", t->fullName);
        fd->type = typeFromSig(r, a, &ctx);
        bool ts;
        attributeArgU32(a, (f << 5) | 1, "ThreadStaticAttribute", &ts);
        fd->isThreadStatic = fd->isStatic && ts;
        fd->rva = (flags & 0x100) ? a->fieldRva(f) : 0;
        t->fields.push(fd);
    }
    if (t->kind == kValue && !inlineLength && t->name && textLen(t->name) > 13)
    {
        uint32_t n = textLen(t->name);
        if (sameText(t->name + n - 13, "e__FixedBuffer"))
        {
            for (uint32_t i = 0; i < t->fields.count; ++i)
            {
                Field* f = t->fields[i];
                if (f->isStatic)
                    continue;
                uint32_t es = f->type->kind == kPrim ? primSize(f->type->prim) : 0;
                uint32_t layout = a->classSize(t->row);
                if (es && layout > es)
                    inlineLength = layout / es;
                break;
            }
        }
    }
    if (inlineLength > 1)
        for (uint32_t i = 0; i < t->fields.count; ++i)
            if (!t->fields[i]->isStatic)
                t->fields[i]->inlineLength = inlineLength;
}

static void fieldShape(Type* ft, uint32_t* size, uint32_t* align)
{
    if (ft->kind == kPrim)
    {
        uint32_t s = primSize(ft->prim);
        *size = s;
        *align = s ? s : 1;
        return;
    }
    if (ft->kind == kValue)
    {
        requireLayout(ft);
        *size = ft->size;
        *align = ft->align;
        return;
    }
    *size = gWorld->target->pointerSize;
    *align = *size;
}

static uint32_t declaredOffset(Type* t, Field* f)
{
    if (gWorld->target->bigEndian && t->fullName && sameText(t->fullName, "System.Decimal+DecCalc"))
    {
        if (sameText(f->name, "ulo"))
            return 12;
        if (sameText(f->name, "umid"))
            return 8;
    }
    return t->asmb->fieldOffset(f->token & 0xFFFFFF);
}

static bool highHalfFirst(Type* t)
{
    return gWorld->target->bigEndian && t->fullName &&
           (sameText(t->fullName, "System.Int128") || sameText(t->fullName, "System.UInt128"));
}

void requireLayout(Type* t)
{
    if (t->layoutDone)
        return;
    t->layoutDone = true;
    UnfinishedType unfinished(t);
    if (t->kind == kPrim)
    {
        t->size = primSize(t->prim);
        t->align = t->size ? t->size : 1;
        return;
    }
    if (t->kind != kClass && t->kind != kValue)
    {
        t->size = gWorld->target->pointerSize;
        t->align = t->size;
        return;
    }
    if (t->key[0] == 'o')
        fail("layout of an open generic type:", t->key);
    requireFields(t);
    if (t->isInterface)
    {
        t->size = 0;
        t->align = 4;
        return;
    }
    if (t->known && t->known->size != 0xFFFFFFFFu)
    {
        Type* b = t->kind == kClass ? baseOf(t) : 0;
        if (b)
            requireLayout(b);
        t->size = t->known->size;
        t->align = b ? b->align : 1;
        for (uint32_t i = 0; i < t->fields.count; ++i)
        {
            Field* f = t->fields[i];
            if (f->isStatic)
                continue;
            uint32_t* off = (uint32_t*)gWorld->map.fields.get(memberKey(t->key, f->token));
            if (!off)
                fail("arcmap lacks a field offset for", t->fullName);
            f->offset = *off;
            f->placed = true;
            uint32_t fs, fa;
            fieldShape(f->type, &fs, &fa);
            if (fa > t->align)
                t->align = fa;
        }
        if (t->isObject && t->align < gWorld->target->pointerSize)
            t->align = gWorld->target->pointerSize;
        return;
    }
    uint32_t offset = 0;
    uint32_t align = 1;
    if (t->kind == kClass)
    {
        Type* b = baseOf(t);
        if (b)
        {
            requireLayout(b);
            offset = b->size;
            align = b->align;
        }
        if (t->isObject)
        {
            offset = gWorld->target->pointerSize;
            align = offset;
        }
    }
    const uint32_t start = offset;
    const bool isExplicit = (t->asmb->col(tTypeDef, t->row, 0) & 0x10) != 0;
    const uint32_t packing = t->asmb->classPacking(t->row);
    const bool isReversed = highHalfFirst(t);
    for (uint32_t i = 0; i < t->fields.count; ++i)
    {
        Field* f = t->fields[isReversed ? t->fields.count - 1 - i : i];
        if (f->isStatic)
            continue;
        uint32_t fs, fa;
        fieldShape(f->type, &fs, &fa);
        if (f->inlineLength > 1)
            fs *= f->inlineLength;
        if (packing && fa > packing && !containsRefs(f->type) && !isRef(f->type))
            fa = packing;
        f->offset = isExplicit ? start + declaredOffset(t, f) : (offset + fa - 1) & ~(fa - 1);
        f->placed = true;
        if (f->offset + fs > offset)
            offset = f->offset + fs;
        if (fa > align)
            align = fa;
    }
    if (t->kind == kValue)
    {
        uint32_t declared = t->asmb->classSize(t->row);
        if (offset < declared)
            offset = declared;
        if (!offset)
            offset = 1;
    }
    t->size = (offset + align - 1) & ~(align - 1);
    t->align = align;
}

uint32_t valueSize(Type* t)
{
    if (t->kind == kPrim)
        return primSize(t->prim);
    if (t->kind == kValue)
    {
        requireLayout(t);
        return t->size;
    }
    return gWorld->target->pointerSize;
}

uint32_t valueAlign(Type* t)
{
    if (t->kind == kPrim)
        return primSize(t->prim) ? primSize(t->prim) : 1;
    if (t->kind == kValue)
    {
        requireLayout(t);
        return t->align;
    }
    return gWorld->target->pointerSize;
}

bool containsRefs(Type* t)
{
    if (t->kind != kClass && t->kind != kValue)
        return false;
    for (Type* x = t; x; x = x->kind == kValue ? 0 : baseOf(x))
    {
        requireFields(x);
        for (uint32_t i = 0; i < x->fields.count; ++i)
        {
            Field* f = x->fields[i];
            if (f->isStatic)
                continue;
            if (isRef(f->type) || (f->type->kind == kValue && containsRefs(f->type)))
                return true;
        }
    }
    return false;
}

Field* fieldOf(Type* t, uint32_t token)
{
    requireFields(t);
    for (uint32_t i = 0; i < t->fields.count; ++i)
        if (t->fields[i]->token == token)
            return t->fields[i];
    return 0;
}

static Field* findFieldByName(Type* t, const char* name)
{
    for (Type* x = t; x; x = baseOf(x))
    {
        requireFields(x);
        for (uint32_t i = 0; i < x->fields.count; ++i)
            if (sameText(x->fields[i]->name, name))
                return x->fields[i];
    }
    fail("field not found:", name);
}

Field* fieldFromToken(Assembly* a, uint32_t token, const GenCtx* ctx)
{
    uint32_t table = token >> 24, row = token & 0xFFFFFF;
    if (table == tField)
    {
        Type* owner = defType(a, a->fieldOwner(row), 0, 0);
        return findFieldByName(owner, a->str(a->col(tField, row, 1)));
    }
    if (table != tMemberRef)
        fail("bad field token");
    uint32_t parent = a->col(tMemberRef, row, 0);
    uint32_t tag = parent & 7, index = parent >> 3;
    uint32_t ptoken = (tag == 0 ? (uint32_t)tTypeDef : tag == 1 ? (uint32_t)tTypeRef : tag == 4 ? (uint32_t)tTypeSpec : 0u) << 24 | index;
    if (!(ptoken >> 24))
        fail("field reference with an unsupported parent");
    Type* owner = typeFromToken(a, ptoken, ctx);
    if (owner->kind == kPrim)
        owner = holderOf(owner->prim);
    return findFieldByName(owner, a->str(a->col(tMemberRef, row, 1)));
}

GenCtx ctxOf(Method* m)
{
    return GenCtx{m->owner->args, m->owner->argCount, m->margs, m->margCount};
}

static const char* sigKeyFrom(Assembly* a, Blob b, const GenCtx* ctx, uint32_t* genericOut)
{
    SigReader r{b.at, b.at + b.size};
    uint8_t conv = r.byte();
    uint32_t gen = (conv & 0x10) ? r.compressed() : 0;
    if (genericOut)
        *genericOut = gen;
    uint32_t n = r.compressed();
    Type* ret = typeFromSig(r, a, ctx);
    Text key;
    key.add(ret->key);
    key.addChar('(');
    for (uint32_t i = 0; i < n; ++i)
    {
        if (r.peek() == 0x41)
            r.byte();
        if (i)
            key.addChar(',');
        key.add(typeFromSig(r, a, ctx)->key);
    }
    key.addChar(')');
    return key.intern();
}

static const char* slotKey(Type* owner, Assembly* a, uint32_t row)
{
    GenCtx ctx{owner->args, owner->argCount, 0, 0};
    Blob b = a->blob(a->col(tMethodDef, row, 4));
    SigReader r{b.at, b.at + b.size};
    uint8_t conv = r.byte();
    if (conv & 0x10)
        r.compressed();
    uint32_t n = r.compressed();
    Type* ret = typeFromSig(r, a, &ctx);
    Text key;
    key.add(a->str(a->col(tMethodDef, row, 3)));
    key.addChar('(');
    for (uint32_t i = 0; i < n; ++i)
    {
        if (i)
            key.addChar(',');
        key.add(typeFromSig(r, a, &ctx)->key);
    }
    key.addChar(')');
    key.add(ret->key);
    return key.intern();
}

const char* sigKeyOf(Method* m)
{
    GenCtx ctx{m->owner->args, m->owner->argCount, 0, 0};
    return sigKeyFrom(m->asmb, m->asmb->blob(m->asmb->col(tMethodDef, m->row, 4)), &ctx, 0);
}

static void decodeSig(Method* m)
{
    GenCtx ctx = ctxOf(m);
    Blob b = m->asmb->blob(m->asmb->col(tMethodDef, m->row, 4));
    SigReader r{b.at, b.at + b.size};
    uint8_t conv = r.byte();
    m->hasThis = (conv & 0x20) != 0;
    m->genericParams = (conv & 0x10) ? r.compressed() : 0;
    uint32_t n = r.compressed();
    m->ret = typeFromSig(r, m->asmb, &ctx);
    m->params = allocArray<Type*>(n + 1);
    m->paramCount = n;
    for (uint32_t i = 0; i < n; ++i)
        m->params[i] = typeFromSig(r, m->asmb, &ctx);
}

static uint32_t paramCountOf(Assembly* a, uint32_t row, uint32_t* generic)
{
    Blob b = a->blob(a->col(tMethodDef, row, 4));
    SigReader r{b.at, b.at + b.size};
    uint8_t conv = r.byte();
    *generic = (conv & 0x10) ? r.compressed() : 0;
    return r.compressed();
}

static bool patchParamsAgree(Assembly* ta, uint32_t trow, uint32_t tflags, Assembly* pa, uint32_t prow)
{
    const bool isConstructor = sameText(ta->str(ta->col(tMethodDef, trow, 3)), ".ctor");
    if (!isConstructor && !(tflags & 0x10))
        return true;
    Blob tb = ta->blob(ta->col(tMethodDef, trow, 4));
    Blob pb = pa->blob(pa->col(tMethodDef, prow, 4));
    SigReader tr{tb.at, tb.at + tb.size};
    SigReader pr{pb.at, pb.at + pb.size};
    if (tr.byte() & 0x10)
        tr.compressed();
    if (pr.byte() & 0x10)
        pr.compressed();
    uint32_t tn = tr.compressed(), pn = pr.compressed();
    typeFromSig(tr, ta, 0);
    typeFromSig(pr, pa, 0);
    if (isConstructor)
        typeFromSig(pr, pa, 0);
    for (uint32_t i = 0; i < tn && i < pn; ++i)
    {
        Type* t = typeFromSig(tr, ta, 0);
        Type* p = typeFromSig(pr, pa, 0);
        if (isConstructor && t != p)
            return false;
        if (t->kind == kByRef && p->kind == kByRef && t->elem->kind == kPrim && p->elem->kind == kPrim && t->elem != p->elem)
            return false;
    }
    return true;
}

static uint32_t swapEndianHelper(Type* owner, uint32_t row)
{
    if (!gWorld->target->bigEndian || !sameText(owner->name, "BinaryPrimitives") || !sameText(owner->ns, "System.Buffers.Binary"))
        return row;
    Assembly* a = owner->asmb;
    const char* name = a->str(a->col(tMethodDef, row, 3));
    const char* big = 0;
    uint32_t n = textLen(name);
    Text other;
    for (uint32_t i = 0; i + 9 <= n; ++i)
    {
        if (sameBytes(name + i, "BigEndian", 9))
        {
            other.add(name, i);
            other.add("LittleEndian");
            other.add(name + i + 9);
            big = name;
            break;
        }
        if (i + 12 <= n && sameBytes(name + i, "LittleEndian", 12))
        {
            other.add(name, i);
            other.add("BigEndian");
            other.add(name + i + 12);
            big = name;
            break;
        }
    }
    if (!big)
        return row;
    GenCtx sym{0, 0, 0, 0};
    const char* key = sigKeyFrom(a, a->blob(a->col(tMethodDef, row, 4)), &sym, 0);
    for (uint32_t m = a->typeMethodStart(owner->row); m < a->typeMethodEnd(owner->row); ++m)
        if (sameText(a->str(a->col(tMethodDef, m, 3)), other.data) && sameText(sigKeyFrom(a, a->blob(a->col(tMethodDef, m, 4)), &sym, 0), key))
            return m;
    fail("endian twin missing:", name);
}

static uint32_t linkedFunction(const char* name)
{
    const uint32_t* addr = (const uint32_t*)gWorld->map.runtime.get(name);
    return addr && *addr < 0x10000000u ? *addr : 0;
}

Method* methodFromDef(Type* owner, uint32_t row, Type** margs, uint32_t margCount)
{
    row = swapEndianHelper(owner, row);
    Assembly* a = owner->asmb;
    if (gWorld->map.patches.count)
    {
        Text pkey;
        pkey.add(owner->fullName);
        pkey.add("::");
        pkey.add(a->str(a->col(tMethodDef, row, 3)));
        Vec<uint32_t>* candidates = (Vec<uint32_t>*)gWorld->map.patches.get(pkey.data);
        if (candidates)
        {
            uint32_t tflags = a->col(tMethodDef, row, 2);
            uint32_t tgen;
            uint32_t wantParams = paramCountOf(a, row, &tgen) + ((tflags & 0x10) ? 0 : 1);
            uint32_t wantGeneric = owner->argCount + margCount;
            Assembly* g = gWorld->game;
            for (uint32_t i = 0; i < candidates->count; ++i)
            {
                uint32_t prow = (*candidates)[i] & 0xFFFFFF;
                uint32_t pgen;
                uint32_t pparams = paramCountOf(g, prow, &pgen);
                uint32_t gp = 0;
                uint32_t owner2 = (prow << 1) | 1;
                for (uint32_t k = 1; k <= g->rows[tGenericParam]; ++k)
                    if (g->col(tGenericParam, k, 2) == owner2)
                        ++gp;
                if (gp != wantGeneric || pparams != wantParams)
                    continue;
                if (!patchParamsAgree(a, row, tflags, g, prow))
                    continue;
                Type* holder = defType(g, g->methodOwner(prow), 0, 0);
                Type* all[32];
                uint32_t n = 0;
                for (uint32_t k = 0; k < owner->argCount && n < 32; ++k)
                    all[n++] = owner->args[k];
                for (uint32_t k = 0; k < margCount && n < 32; ++k)
                    all[n++] = margs[k];
                return methodFromDef(holder, prow, all, n);
            }
        }
    }
    Text key;
    key.add(owner->key);
    key.add("::");
    key.addHex(0x06000000 | row, 0);
    if (margCount)
    {
        key.addChar('<');
        for (uint32_t i = 0; i < margCount; ++i)
        {
            if (i)
                key.addChar(',');
            key.add(margs[i]->key);
        }
        key.addChar('>');
    }
    Method* found = (Method*)gWorld->methodByKey.get(key.data);
    if (found)
        return found;
    Method* m = (Method*)alloc(sizeof(Method));
    zeroBytes(m, sizeof(Method));
    m->owner = owner;
    m->asmb = a;
    m->row = row;
    if (margCount)
    {
        m->margs = allocArray<Type*>(margCount);
        for (uint32_t i = 0; i < margCount; ++i)
            m->margs[i] = margs[i];
    }
    m->margCount = margCount;
    m->key = key.intern();
    m->name = a->str(a->col(tMethodDef, row, 3));
    m->flags = a->col(tMethodDef, row, 2);
    m->implFlags = a->col(tMethodDef, row, 1);
    m->isStatic = (m->flags & 0x10) != 0;
    m->isAbstract = (m->flags & 0x400) != 0;
    m->isVirtual = (m->flags & 0x40) != 0 && (m->flags & 0x20) == 0 && owner->kind != kValue;
    m->compileIndex = -1;
    m->requestedBy = 0;
    if (m->flags & 0x2000)
    {
        for (uint32_t i = 1; i <= a->rows[tImplMap]; ++i)
        {
            uint32_t fwd = a->col(tImplMap, i, 1);
            if ((fwd & 1) != 1 || (fwd >> 1) != row)
                continue;
            const char* module = a->str(a->col(tModuleRef, a->col(tImplMap, i, 3), 0));
            const char* entry = a->str(a->col(tImplMap, i, 2));
            if (sameText(module, "rt"))
                m->rtNative = entry;
            else
                m->nativeAddr = linkedFunction(entry);
        }
    }
    if (!(owner->key[0] == 'o'))
        m->known = (const MapMethod*)gWorld->map.methods.get(m->key);
    decodeSig(m);
    gWorld->methodByKey.put(m->key, m);
    return m;
}

static uint32_t sameInSwap(Type* owner, Assembly* from, uint32_t row)
{
    if (owner->asmb == from)
        return row;
    GenCtx sym{0, 0, 0, 0};
    const char* name = from->str(from->col(tMethodDef, row, 3));
    const char* wanted = sigKeyFrom(from, from->blob(from->col(tMethodDef, row, 4)), &sym, 0);
    Assembly* a = owner->asmb;
    for (uint32_t m = a->typeMethodStart(owner->row); m < a->typeMethodEnd(owner->row); ++m)
        if (sameText(a->str(a->col(tMethodDef, m, 3)), name) && sameText(sigKeyFrom(a, a->blob(a->col(tMethodDef, m, 4)), &sym, 0), wanted))
            return m;
    fail("swap type lacks", name);
}

static const char* refFullName(Assembly* a, uint32_t row)
{
    uint32_t scope = a->col(tTypeRef, row, 0);
    const char* name = a->str(a->col(tTypeRef, row, 1));
    const char* ns = a->str(a->col(tTypeRef, row, 2));
    Text out;
    if ((scope & 3) == 3 && (scope >> 2))
    {
        out.add(refFullName(a, scope >> 2));
        out.addChar('+');
        out.add(name);
        return out.intern();
    }
    if (*ns)
    {
        out.add(ns);
        out.addChar('.');
    }
    out.add(name);
    return out.intern();
}

static const char* codedTypeName(Assembly* a, uint32_t coded)
{
    uint32_t tag = coded & 3, index = coded >> 2;
    if (tag == 0)
        return defFullName(a, index, '+');
    if (tag == 1)
        return refFullName(a, index);
    return 0;
}

static bool sameSigType(Assembly* a, SigReader& x, Assembly* b, SigReader& y);

static bool sameCoded(Assembly* a, SigReader& x, Assembly* b, SigReader& y)
{
    uint32_t cx = x.compressed(), cy = y.compressed();
    if ((cx & 3) == 2 || (cy & 3) == 2)
    {
        if ((cx & 3) != 2 || (cy & 3) != 2)
            return false;
        Blob bx = a->blob(a->col(tTypeSpec, cx >> 2, 0));
        Blob by = b->blob(b->col(tTypeSpec, cy >> 2, 0));
        SigReader sx{bx.at, bx.at + bx.size};
        SigReader sy{by.at, by.at + by.size};
        return sameSigType(a, sx, b, sy);
    }
    return sameText(codedTypeName(a, cx), codedTypeName(b, cy));
}

static bool sameSigType(Assembly* a, SigReader& x, Assembly* b, SigReader& y)
{
    uint8_t ex = x.byte(), ey = y.byte();
    if (ex != ey)
        return false;
    switch (ex)
    {
        case 0x0F: case 0x10: case 0x1D: case 0x45:
            return sameSigType(a, x, b, y);
        case 0x11: case 0x12:
            return sameCoded(a, x, b, y);
        case 0x13: case 0x1E:
            return x.compressed() == y.compressed();
        case 0x1F: case 0x20:
            return sameCoded(a, x, b, y) && sameSigType(a, x, b, y);
        case 0x14:
        {
            if (!sameSigType(a, x, b, y))
                return false;
            if (x.compressed() != y.compressed())
                return false;
            uint32_t n = x.compressed();
            if (n != y.compressed())
                return false;
            for (uint32_t i = 0; i < n; ++i)
                if (x.compressed() != y.compressed())
                    return false;
            n = x.compressed();
            if (n != y.compressed())
                return false;
            for (uint32_t i = 0; i < n; ++i)
                if (x.compressed() != y.compressed())
                    return false;
            return true;
        }
        case 0x15:
        {
            if (x.byte() != y.byte() || !sameCoded(a, x, b, y))
                return false;
            uint32_t n = x.compressed();
            if (n != y.compressed())
                return false;
            for (uint32_t i = 0; i < n; ++i)
                if (!sameSigType(a, x, b, y))
                    return false;
            return true;
        }
        case 0x1B:
        {
            uint8_t cx = x.byte(), cy = y.byte();
            if (cx != cy)
                return false;
            if (cx & 0x10)
                if (x.compressed() != y.compressed())
                    return false;
            uint32_t n = x.compressed();
            if (n != y.compressed())
                return false;
            for (uint32_t i = 0; i <= n; ++i)
                if (!sameSigType(a, x, b, y))
                    return false;
            return true;
        }
        default:
            return true;
    }
}

static bool sameMethodSig(Assembly* a, Blob sa, Assembly* b, Blob sb)
{
    SigReader x{sa.at, sa.at + sa.size};
    SigReader y{sb.at, sb.at + sb.size};
    uint8_t cx = x.byte(), cy = y.byte();
    if ((cx & 0x3F) != (cy & 0x3F))
        return false;
    if (cx & 0x10)
        if (x.compressed() != y.compressed())
            return false;
    uint32_t n = x.compressed();
    if (n != y.compressed())
        return false;
    for (uint32_t i = 0; i <= n; ++i)
        if (!sameSigType(a, x, b, y))
            return false;
    return true;
}

static Method* mdArrayMethod(Type* arr, const char* name, Assembly* a, Blob sig, const GenCtx* ctx)
{
    SigReader r{sig.at, sig.at + sig.size};
    uint8_t conv = r.byte();
    uint32_t n = r.compressed();
    Text key;
    key.add(arr->key);
    key.add("::");
    key.add(name);
    key.addChar('/');
    key.addU32(n);
    Method* found = (Method*)gWorld->methodByKey.get(key.data);
    if (found)
        return found;
    Method* m = (Method*)alloc(sizeof(Method));
    zeroBytes(m, sizeof(Method));
    m->owner = arr;
    m->asmb = a;
    m->name = name;
    m->key = key.intern();
    m->hasThis = (conv & 0x20) != 0;
    m->compileIndex = -1;
    m->ret = typeFromSig(r, a, ctx);
    m->params = allocArray<Type*>(n + 1);
    m->paramCount = n;
    for (uint32_t i = 0; i < n; ++i)
        m->params[i] = typeFromSig(r, a, ctx);
    gWorld->methodByKey.put(m->key, m);
    return m;
}

static Method* memberMethod(Assembly* a, uint32_t row, const GenCtx* ctx, Type** margs, uint32_t margCount)
{
    const char* name = a->str(a->col(tMemberRef, row, 1));
    uint32_t parent = a->col(tMemberRef, row, 0);
    uint32_t tag = parent & 7, index = parent >> 3;
    Type* ptype;
    if (tag == 3)
    {
        Type* owner = defType(a, a->methodOwner(index), 0, 0);
        return methodFromDef(owner, sameInSwap(owner, a, index), margs, margCount);
    }
    uint32_t ptoken = (tag == 0 ? (uint32_t)tTypeDef : tag == 1 ? (uint32_t)tTypeRef : tag == 4 ? (uint32_t)tTypeSpec : 0u) << 24 | index;
    if (!(ptoken >> 24))
        fail("method reference with an unsupported parent:", name);
    ptype = typeFromToken(a, ptoken, ctx);
    if (ptype->kind == kMdArray)
        return mdArrayMethod(ptype, name, a, a->blob(a->col(tMemberRef, row, 2)), ctx);
    Type* start;
    if (ptype->kind == kArray || ptype->kind == kMdArray)
        start = gWorld->array;
    else if (ptype->kind == kPrim)
        start = holderOf(ptype->prim);
    else
        start = ptype;
    GenCtx sym{0, 0, 0, 0};
    uint32_t wantedGeneric;
    const char* wanted = sigKeyFrom(a, a->blob(a->col(tMemberRef, row, 2)), &sym, &wantedGeneric);
    for (Type* owner = start; owner; owner = baseOf(owner))
    {
        Assembly* oa = owner->asmb;
        uint32_t found = 0, foundCount = 0;
        for (uint32_t m = oa->typeMethodStart(owner->row); m < oa->typeMethodEnd(owner->row); ++m)
        {
            if (!sameText(oa->str(oa->col(tMethodDef, m, 3)), name))
                continue;
            uint32_t gen;
            const char* key = sigKeyFrom(oa, oa->blob(oa->col(tMethodDef, m, 4)), &sym, &gen);
            if (gen != wantedGeneric || !sameText(key, wanted))
                continue;
            if (!found)
                found = m;
            ++foundCount;
        }
        if (!found)
            continue;
        if (foundCount > 1)
        {
            Blob want = a->blob(a->col(tMemberRef, row, 2));
            for (uint32_t m = oa->typeMethodStart(owner->row); m < oa->typeMethodEnd(owner->row); ++m)
            {
                if (!sameText(oa->str(oa->col(tMethodDef, m, 3)), name))
                    continue;
                Blob have = oa->blob(oa->col(tMethodDef, m, 4));
                if (sameMethodSig(a, want, oa, have))
                    return methodFromDef(owner, m, margs, margCount);
            }
            Text where;
            where.add(fullName(owner));
            where.add("::");
            where.add(name);
            fail("ambiguous method reference:", where.intern());
        }
        return methodFromDef(owner, found, margs, margCount);
    }
    Text missing;
    missing.add(fullName(start));
    missing.add("::");
    missing.add(name);
    fail("method not found:", missing.intern());
}

Method* methodFromToken(Assembly* a, uint32_t token, const GenCtx* ctx)
{
    uint32_t table = token >> 24, row = token & 0xFFFFFF;
    if (table == tMethodDef)
    {
        Type* owner = defType(a, a->methodOwner(row), 0, 0);
        return methodFromDef(owner, sameInSwap(owner, a, row), 0, 0);
    }
    if (table == tMemberRef)
        return memberMethod(a, row, ctx, 0, 0);
    if (table == tMethodSpec)
    {
        uint32_t method = a->col(tMethodSpec, row, 0);
        Blob b = a->blob(a->col(tMethodSpec, row, 1));
        SigReader r{b.at, b.at + b.size};
        if (r.byte() != 0x0A)
            fail("bad method instantiation signature");
        uint32_t n = r.compressed();
        Type* margs[32];
        if (n > 32)
            fail("too many generic method arguments");
        for (uint32_t i = 0; i < n; ++i)
            margs[i] = typeFromSig(r, a, ctx);
        uint32_t tag = method & 1, index = method >> 1;
        if (tag == 0)
        {
            Type* owner = defType(a, a->methodOwner(index), 0, 0);
            return methodFromDef(owner, sameInSwap(owner, a, index), margs, n);
        }
        return memberMethod(a, index, ctx, margs, n);
    }
    fail("bad method token");
}

Method* findMethodByName(Type* t, const char* name, uint32_t paramCount)
{
    Assembly* a = t->asmb;
    for (uint32_t m = a->typeMethodStart(t->row); m < a->typeMethodEnd(t->row); ++m)
    {
        if (!sameText(a->str(a->col(tMethodDef, m, 3)), name))
            continue;
        uint32_t gen;
        if (paramCountOf(a, m, &gen) == paramCount)
            return methodFromDef(t, m, 0, 0);
    }
    return 0;
}

Method* stringCtor(Method* ctor)
{
    Type* s = ctor->owner;
    Assembly* a = s->asmb;
    for (uint32_t m = a->typeMethodStart(s->row); m < a->typeMethodEnd(s->row); ++m)
    {
        if (!sameText(a->str(a->col(tMethodDef, m, 3)), "Ctor"))
            continue;
        Method* c = methodFromDef(s, m, 0, 0);
        if (c->paramCount != ctor->paramCount)
            continue;
        bool same = true;
        for (uint32_t i = 0; i < c->paramCount && same; ++i)
            same = c->params[i] == ctor->params[i];
        if (same)
            return c;
    }
    fail("no String.Ctor matches a string constructor");
}

Vec<SlotInfo>& slotsOf(Type* t)
{
    if (t->slotsDone)
        return t->slots;
    t->slotsDone = true;
    UnfinishedType unfinished(t);
    Type* b = baseOf(t);
    if (b)
    {
        Vec<SlotInfo>& inherited = slotsOf(b);
        for (uint32_t i = 0; i < inherited.count; ++i)
            t->slots.push(inherited[i]);
    }
    if (t->kind != kClass && t->kind != kValue)
        return t->slots;
    Assembly* a = t->asmb;
    for (uint32_t m = a->typeMethodStart(t->row); m < a->typeMethodEnd(t->row); ++m)
    {
        uint32_t flags = a->col(tMethodDef, m, 2);
        if (!(flags & 0x40))
            continue;
        const char* key = slotKey(t, a, m);
        int index = -1;
        if (!(flags & 0x100))
            for (int k = (int)t->slots.count - 1; k >= 0; --k)
                if (sameText(t->slots[(uint32_t)k].key, key))
                {
                    index = k;
                    break;
                }
        SlotInfo s{key, methodFromDef(t, m, 0, 0), t, (flags & 0x400) != 0};
        if (index >= 0)
            t->slots[(uint32_t)index] = s;
        else
            t->slots.push(s);
    }
    GenCtx ctx{t->args, t->argCount, 0, 0};
    for (uint32_t i = 1; i <= a->rows[tMethodImpl]; ++i)
    {
        if (a->col(tMethodImpl, i, 0) != t->row)
            continue;
        uint32_t bodyCoded = a->col(tMethodImpl, i, 1);
        uint32_t declCoded = a->col(tMethodImpl, i, 2);
        uint32_t bodyToken = ((bodyCoded & 1) ? (uint32_t)tMemberRef : (uint32_t)tMethodDef) << 24 | (bodyCoded >> 1);
        uint32_t declToken = ((declCoded & 1) ? (uint32_t)tMemberRef : (uint32_t)tMethodDef) << 24 | (declCoded >> 1);
        Method* decl = methodFromToken(a, declToken, &ctx);
        Method* body = methodFromToken(a, bodyToken, &ctx);
        if (decl->owner->isInterface || body->owner != t)
            continue;
        const char* key = slotKey(decl->owner, decl->asmb, decl->row);
        for (int k = (int)t->slots.count - 1; k >= 0; --k)
            if (sameText(t->slots[(uint32_t)k].key, key))
            {
                t->slots[(uint32_t)k] = SlotInfo{key, body, t, false};
                break;
            }
    }
    return t->slots;
}

int slotOf(Type* t, Method* m)
{
    const char* key = slotKey(m->owner, m->asmb, m->row);
    Vec<SlotInfo>& slots = slotsOf(t);
    for (int k = (int)slots.count - 1; k >= 0; --k)
        if (sameText(slots[(uint32_t)k].key, key))
            return k;
    fail("no vtable slot for", m->key);
}

Vec<Type*>& interfacesOf(Type* t)
{
    if (t->ifacesDone)
        return t->ifaces;
    t->ifacesDone = true;
    UnfinishedType unfinished(t);
    if (t->kind != kClass && t->kind != kValue)
        return t->ifaces;
    Type* b = baseOf(t);
    if (b)
    {
        Vec<Type*>& inherited = interfacesOf(b);
        for (uint32_t i = 0; i < inherited.count; ++i)
            t->ifaces.push(inherited[i]);
    }
    Assembly* a = t->asmb;
    GenCtx ctx{t->args, t->argCount, 0, 0};
    for (uint32_t i = 1; i <= a->rows[tInterfaceImpl]; ++i)
    {
        if (a->col(tInterfaceImpl, i, 0) != t->row)
            continue;
        uint32_t coded = a->col(tInterfaceImpl, i, 1);
        uint32_t tag = coded & 3, index = coded >> 2;
        uint32_t token = (tag == 0 ? (uint32_t)tTypeDef : tag == 1 ? (uint32_t)tTypeRef : (uint32_t)tTypeSpec) << 24 | index;
        Type* it = typeFromToken(a, token, &ctx);
        if (it->kind != kClass)
            continue;
        bool have = false;
        for (uint32_t k = 0; k < t->ifaces.count && !have; ++k)
            have = t->ifaces[k] == it;
        if (!have)
            t->ifaces.push(it);
    }
    return t->ifaces;
}

enum Variance : uint8_t { vaNone = 0, vaCovariant = 1, vaContravariant = 2 };

static const uint8_t* varianceOf(Type* t)
{
    if (t->variance)
        return t->variance;
    t->variance = allocArray<uint8_t>(t->argCount);
    zeroBytes(t->variance, t->argCount);
    Assembly* a = t->asmb;
    for (uint32_t i = 1; i <= a->rows[tGenericParam]; ++i)
        if (a->col(tGenericParam, i, 2) == (t->row << 1))
            t->variance[a->col(tGenericParam, i, 0)] = a->col(tGenericParam, i, 1) & 3;
    return t->variance;
}

static bool isArrayIface(Type* iface)
{
    if (iface->kind != kClass || iface->asmb != gWorld->core)
        return false;
    if (!iface->argCount)
        return sameText(iface->fullName, "System.Collections.IEnumerable");
    static const char* const kNames[] = {"IEnumerable`1", "ICollection`1", "IList`1", "IReadOnlyCollection`1", "IReadOnlyList`1"};
    if (!sameText(iface->ns, "System.Collections.Generic"))
        return false;
    for (const char* name : kNames)
        if (sameText(iface->name, name))
            return true;
    return false;
}

static bool assignable(Type* from, Type* to)
{
    if (from == to)
        return true;
    if (!isRef(from) || !isRef(to))
        return false;
    if (to->isObject)
        return true;
    if (to->kind == kArray)
        return from->kind == kArray && assignable(from->elem, to->elem);
    if (to->isInterface)
        return ifaceSource(from, to) != 0;
    return derivesFrom(from->kind == kArray ? gWorld->array : from, to);
}

static bool variantMatch(Type* have, Type* wanted)
{
    if (have->row != wanted->row || have->asmb != wanted->asmb || !have->argCount)
        return false;
    const uint8_t* variance = varianceOf(have);
    for (uint32_t i = 0; i < have->argCount; ++i)
    {
        Type* h = have->args[i];
        Type* w = wanted->args[i];
        if (h == w || (variance[i] == vaCovariant && assignable(h, w)) || (variance[i] == vaContravariant && assignable(w, h)))
            continue;
        return false;
    }
    return true;
}

bool isVariantIface(Type* iface)
{
    if (isArrayIface(iface))
        return true;
    if (iface->kind != kClass || !iface->isInterface)
        return false;
    for (uint32_t i = 0; i < iface->argCount; ++i)
        if (varianceOf(iface)[i] != vaNone)
            return true;
    return false;
}

Type* ifaceSource(Type* t, Type* iface)
{
    if (t == iface)
        return iface;
    if (t->kind == kArray)
        return isArrayIface(iface) && (!iface->argCount || assignable(t->elem, iface->args[0])) ? iface : 0;
    Vec<Type*>& ifaces = interfacesOf(t);
    for (uint32_t i = 0; i < ifaces.count; ++i)
        if (ifaces[i] == iface)
            return iface;
    if (t->isInterface && variantMatch(t, iface))
        return t;
    for (uint32_t i = 0; i < ifaces.count; ++i)
        if (variantMatch(ifaces[i], iface))
            return ifaces[i];
    return 0;
}

uint32_t interfaceSlot(Method* m)
{
    Type* t = m->owner;
    Assembly* a = t->asmb;
    uint32_t index = 0;
    for (uint32_t r = a->typeMethodStart(t->row); r < a->typeMethodEnd(t->row); ++r, ++index)
        if (r == m->row)
            return index;
    fail("interface slot not found for", m->key);
}

static Method* implDecl(Type* t, uint32_t declCoded, Method* forDecl)
{
    uint32_t declToken = ((declCoded & 1) ? (uint32_t)tMemberRef : (uint32_t)tMethodDef) << 24 | (declCoded >> 1);
    GenCtx ctx{t->args, t->argCount, 0, 0};
    if ((declToken >> 24) == tMemberRef && forDecl->margCount)
    {
        GenCtx gctx{t->args, t->argCount, forDecl->margs, forDecl->margCount};
        return memberMethod(t->asmb, declToken & 0xFFFFFF, &gctx, forDecl->margs, forDecl->margCount);
    }
    return methodFromToken(t->asmb, declToken, &ctx);
}

static Method* implBody(Type* t, uint32_t bodyCoded, Method* decl)
{
    uint32_t bodyToken = ((bodyCoded & 1) ? (uint32_t)tMemberRef : (uint32_t)tMethodDef) << 24 | (bodyCoded >> 1);
    if ((bodyToken >> 24) == tMethodDef)
        return methodFromDef(t, bodyToken & 0xFFFFFF, decl->margs, decl->margCount);
    GenCtx ctx{t->args, t->argCount, decl->margs, decl->margCount};
    return memberMethod(t->asmb, bodyToken & 0xFFFFFF, &ctx, decl->margs, decl->margCount);
}

static bool sameDecl(Method* a, Method* b)
{
    return a->owner == b->owner && a->row == b->row;
}

Method* findInterfaceImpl(Type* t, Method* decl)
{
    for (Type* x = t; x; x = baseOf(x))
    {
        Assembly* a = x->asmb;
        for (uint32_t i = 1; i <= a->rows[tMethodImpl]; ++i)
        {
            if (a->col(tMethodImpl, i, 0) != x->row)
                continue;
            Method* d = implDecl(x, a->col(tMethodImpl, i, 2), decl);
            if (d && sameDecl(d, decl))
                return implBody(x, a->col(tMethodImpl, i, 1), decl);
        }
    }
    const char* key = sigKeyOf(decl);
    for (Type* x = t; x; x = baseOf(x))
    {
        Assembly* a = x->asmb;
        for (uint32_t m = a->typeMethodStart(x->row); m < a->typeMethodEnd(x->row); ++m)
        {
            if (!sameText(a->str(a->col(tMethodDef, m, 3)), decl->name))
                continue;
            uint32_t flags = a->col(tMethodDef, m, 2);
            if (!decl->isStatic && !(flags & 0x40))
                continue;
            GenCtx ctx{x->args, x->argCount, 0, 0};
            uint32_t generic;
            if (sameText(sigKeyFrom(a, a->blob(a->col(tMethodDef, m, 4)), &ctx, &generic), key) && generic == decl->genericParams)
                return methodFromDef(x, m, decl->margs, decl->margCount);
        }
    }
    if (!decl->isAbstract)
        return decl;
    Vec<Type*>& ifaces = interfacesOf(t);
    for (uint32_t k = 0; k < ifaces.count; ++k)
    {
        Type* it = ifaces[k];
        Assembly* a = it->asmb;
        for (uint32_t i = 1; i <= a->rows[tMethodImpl]; ++i)
        {
            if (a->col(tMethodImpl, i, 0) != it->row)
                continue;
            Method* d = implDecl(it, a->col(tMethodImpl, i, 2), decl);
            if (d && sameDecl(d, decl))
                return implBody(it, a->col(tMethodImpl, i, 1), decl);
        }
    }
    fail("no interface implementation of", decl->key);
}

Method* findVirtualImpl(Type* t, Method* decl)
{
    int slot = slotOf(t, decl);
    return slotsOf(t)[(uint32_t)slot].decl;
}

const char* fullName(Type* t)
{
    return t->fullName ? t->fullName : t->key;
}

static void indexAssembly(Assembly* a)
{
    for (uint32_t t = 1; t <= a->rows[tTypeDef]; ++t)
    {
        if (a->enclosingType(t))
            continue;
        Text key;
        key.add(a->str(a->col(tTypeDef, t, 2)));
        key.addChar('.');
        key.add(a->str(a->col(tTypeDef, t, 1)));
        if (gWorld->index.get(key.data))
            continue;
        IndexEntry* e = (IndexEntry*)alloc(sizeof(IndexEntry));
        e->asmb = a;
        e->row = t;
        gWorld->index.put(key.intern(), e);
    }
}

void initWorld(World& w)
{
    gWorld = &w;
    indexAssembly(w.core);
    indexAssembly(w.game);
    for (uint32_t i = 0; i < w.framework.count; ++i)
        indexAssembly(w.framework[i]);
    w.object = findCore("System", "Object");
    w.string = findCore("System", "String");
    w.valueType = findCore("System", "ValueType");
    w.array = findCore("System", "Array");
    if (!w.object || !w.string || !w.array)
        fail("the framework lacks System.Object, System.String or System.Array");
}

}
