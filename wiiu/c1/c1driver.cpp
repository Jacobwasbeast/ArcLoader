#include "c1driver.h"
#include "c1target.h"
#include "../rt/arc_helpers.h"
#if defined(_MSC_VER)
#include <setjmp.h>
#endif

namespace c1
{

#if defined(_MSC_VER)
using JumpPoint = jmp_buf;
#define C1_JUMP_POINT(point) setjmp(point)
#else
using JumpPoint = void*[5];
#define C1_JUMP_POINT(point) __builtin_setjmp(point)
#endif
static JumpPoint sJump;
static JumpPoint sMethodJump;
static bool sCanSkipMethod;
static C1Output* sOut;

static void setError(const char* what, const char* detail)
{
    uint32_t n = 0;
    for (const char* p = what; *p && n < sizeof(sOut->error) - 1; ++p)
        sOut->error[n++] = *p;
    if (detail)
    {
        if (n < sizeof(sOut->error) - 1)
            sOut->error[n++] = ' ';
        for (const char* p = detail; *p && n < sizeof(sOut->error) - 1; ++p)
            sOut->error[n++] = *p;
    }
    sOut->error[n] = 0;
}

[[noreturn]] static void jumpTo(JumpPoint& point)
{
#if defined(_MSC_VER)
    longjmp(point, 1);
#else
    __builtin_longjmp(point, 1);
#endif
}

[[noreturn]] static void jumpToDriver()
{
    if (sCanSkipMethod && !gWorld->unfinished)
        jumpTo(sMethodJump);
    jumpTo(sJump);
}

void fail(const char* what, const char* detail)
{
    setError(what, detail);
    jumpToDriver();
}

void failf(const char* what, uint32_t value)
{
    char buf[12];
    int n = 0;
    char digits[12];
    int d = 0;
    do
    {
        digits[d++] = (char)('0' + value % 10);
        value /= 10;
    } while (value);
    while (d)
        buf[n++] = digits[--d];
    buf[n] = 0;
    setError(what, buf);
    jumpToDriver();
}

static Image* sImage;

static uint32_t readable(bool read, uint32_t addr, uint32_t value)
{
    if (!read)
    {
        Text t;
        t.addHex(addr, 8);
        fail("game image word not readable at", t.intern());
    }
    return value;
}

static uint32_t gameInt(uint32_t addr)
{
    uint32_t v = 0;
    bool read = sImage->readInt(addr, &v);
    return readable(read, addr, v);
}

static uint32_t gamePointer(uint32_t addr)
{
    uint32_t v = 0;
    bool read = sImage->readPointer(addr, &v);
    return readable(read, addr, v);
}

static Method* sCompiling;

static int32_t modIndex(const Assembly* a)
{
    for (uint32_t i = 0; i < gWorld->mods.count; ++i)
        if (gWorld->mods[i] == a)
            return static_cast<int32_t>(i);
    return -1;
}

void Compiler::enqueue(Method* m)
{
    if (m->compileIndex >= 0)
        return;
    m->requestedBy = sCompiling;
    m->builtFor = modIndex(m->owner->asmb);
    if (m->builtFor < 0 && sCompiling)
        m->builtFor = sCompiling->builtFor;
    m->compileIndex = static_cast<int32_t>(queued++);
    uint32_t group = static_cast<uint32_t>(m->builtFor + 1);
    while (waiting.count <= group)
        waiting.push(Vec<Method*>());
    waiting[group].push(m);
}

Method* Compiler::nextMethod()
{
    uint32_t group = queue.count ? static_cast<uint32_t>(queue.back()->builtFor + 1) : 0;
    if (group >= waiting.count || !waiting[group].count)
        for (group = 0; group < waiting.count && !waiting[group].count;)
            ++group;
    return group < waiting.count ? queue.push(waiting[group].pop()) : 0;
}

uint32_t Compiler::dataAlloc(uint32_t size, uint32_t align)
{
    while (out.data.count % align)
        out.data.push(0);
    uint32_t at = out.data.count;
    for (uint32_t i = 0; i < size; ++i)
        out.data.push(0);
    return at;
}

void Compiler::dataWord(uint32_t offset, uint32_t value)
{
    w->target->putInt(out.data.items + offset, value);
}

void Compiler::dataAddr(uint32_t offset, uint32_t addr, Method* method)
{
    out.dataFix.push(Fix{offset, fxPointer, addr, method});
    w->target->putPointer(out.data.items + offset, addr);
}

uint32_t Compiler::dataText(const char* s)
{
    uint32_t n = textLen(s) + 1;
    uint32_t at = dataAlloc(n, 1);
    copyBytes(out.data.items + at, s, n);
    return out.dataBase + at;
}

uint32_t Compiler::stringLiteral(const uint16_t* chars, uint32_t n)
{
    Text key;
    key.add("s:");
    for (uint32_t i = 0; i < n; ++i)
        key.addHex(chars[i], 4);
    uint32_t* found = (uint32_t*)strings.get(key.data);
    if (found)
        return *found;
    uint32_t size = rt.stringChars + 2 * (n + 1);
    uint32_t at = dataAlloc(size, 8);
    dataAddr(at, rt.rtString, 0);
    w->target->putInt(out.data.items + at + rt.stringLength, n);
    for (uint32_t i = 0; i < n; ++i)
        w->target->putChar(out.data.items + at + rt.stringChars + i * 2, chars[i]);
    uint32_t* addr = (uint32_t*)alloc(4, 4);
    *addr = out.dataBase + at;
    strings.put(key.intern(), addr);
    return *addr;
}

uint32_t Compiler::doubleConst(uint64_t bits)
{
    Text key;
    key.add("d:");
    key.addHex((uint32_t)(bits >> 32), 8);
    key.addHex((uint32_t)bits, 8);
    uint32_t* found = (uint32_t*)strings.get(key.data);
    if (found)
        return *found;
    uint32_t at = dataAlloc(8, 8);
    w->target->putInt(out.data.items + at, (uint32_t)(w->target->bigEndian ? bits >> 32 : bits));
    w->target->putInt(out.data.items + at + 4, (uint32_t)(w->target->bigEndian ? bits : bits >> 32));
    uint32_t* addr = (uint32_t*)alloc(4, 4);
    *addr = out.dataBase + at;
    strings.put(key.intern(), addr);
    return *addr;
}

uint32_t Compiler::rtOf(Type* t)
{
    if (t->kind == kPrim)
        t = holderOf(t->prim);
    if (t->kind == kMdArray)
        t = arrayOf(t->elem);
    if (t->kind == kByRef)
        fail("runtime type of a byref");
    if (t->rtAddr)
        return t->rtAddr;
    if (t->isInterface && isVariantIface(t))
        usedIfaces.push(t);
    if (t->kind == kArray)
    {
        uint32_t* known = (uint32_t*)w->map.arrays.get(t->elem->key);
        if (known && *known)
        {
            t->rtAddr = *known;
            return t->rtAddr;
        }
    }
    else if (t->known && t->known->rt)
    {
        t->rtAddr = t->known->rt;
        return t->rtAddr;
    }
    uint32_t at = dataAlloc(w->target->rt.size, w->target->pointerSize);
    t->rtData = (int32_t)at;
    t->rtAddr = out.dataBase + at;
    ownedTypes.push(t);
    return t->rtAddr;
}

uint32_t Compiler::newThreadStatic(Field* f)
{
    uint32_t& next = f->threadRaw ? threadBytes : threadSlots;
    uint32_t index = next;
    next += f->threadRaw ? (valueSize(f->type) + 7) & ~7u : 1;
    if (next > mapLayout(w->map, f->threadRaw ? "tls_raw" : "tls_slots"))
        fail("the mods have too many thread-static fields:", f->name);
    return index;
}

uint32_t Compiler::staticAddr(Field* f)
{
    if (f->staticAddr)
        return f->staticAddr;
    if (f->isThreadStatic)
    {
        MapThreadStatic* ts = (MapThreadStatic*)w->map.threadStatics.get(memberKey(f->owner->key, f->token));
        f->threadRaw = ts ? ts->raw : !isRef(f->type);
        f->threadIndex = ts ? ts->index : newThreadStatic(f);
        f->staticAddr = 1;
        return 1;
    }
    uint32_t* known = (uint32_t*)w->map.statics.get(memberKey(f->owner->key, f->token));
    if (known && *known)
    {
        f->staticAddr = *known;
        return f->staticAddr;
    }
    uint32_t size = valueSize(f->type);
    uint32_t align = valueAlign(f->type);
    uint32_t at = dataAlloc(size < 4 ? 4 : size, align < 4 ? 4 : align);
    if (f->rva)
    {
        const uint8_t* raw = f->owner->asmb->rva(f->rva);
        copyBytes(out.data.items + at, raw, size);
    }
    f->staticAddr = out.dataBase + at;
    return f->staticAddr;
}

bool Compiler::cctorOf(Type* t, uint32_t* state, Method** fn)
{
    if (t->kind != kClass && t->kind != kValue)
        return false;
    if (!t->hasCctor)
        return false;
    if (!t->cctorDone)
    {
        t->cctorDone = true;
        UnfinishedType unfinished(t);
        Assembly* a = t->asmb;
        for (uint32_t m = a->typeMethodStart(t->row); m < a->typeMethodEnd(t->row); ++m)
            if (sameText(a->str(a->col(tMethodDef, m, 3)), ".cctor"))
                t->cctor = methodFromDef(t, m, 0, 0);
        MapCctor* known = (MapCctor*)w->map.cctors.get(t->key);
        if (known && known->state)
            t->cctorState = known->state;
        else
            t->cctorState = out.dataBase + dataAlloc(4, 4);
    }
    if (!t->cctor)
        return false;
    *state = t->cctorState;
    *fn = t->cctor;
    return true;
}

uint32_t Compiler::precompiled(Method* m)
{
    if (diagnostics && sCompiling)
        diagnostics->reference(sCompiling, m);
    if (m->replace || !m->known || !m->known->addr || !(m->known->flags & (mmCode | mmRtNative | mmStub)))
        return 0;
    if (diagnostics && (m->known->flags & mmStub))
        diagnostics->unavailable(m);
    return m->known->addr;
}

void Compiler::instantiate(Type* t)
{
    if (t->instantiated)
        return;
    t->instantiated = true;
    instantiated.push(t);
}

void Compiler::wantSlot(Type* owner, int slot)
{
    Text key;
    key.add(owner->key);
    key.addChar('#');
    key.addU32((uint32_t)slot);
    if (slotWanted.get(key.data))
        return;
    slotWanted.put(key.intern(), owner);
    Method* holder = (Method*)alloc(sizeof(Method));
    zeroBytes(holder, sizeof(Method));
    holder->owner = owner;
    holder->codeOffset = (uint32_t)slot;
    slotCalls.push(holder);
}

void Compiler::wantIface(Type* iface, uint32_t slot)
{
    Text key;
    key.add(iface->key);
    key.addChar('#');
    key.addU32(slot);
    if (ifaceWanted.get(key.data))
        return;
    ifaceWanted.put(key.intern(), iface);
    Method* holder = (Method*)alloc(sizeof(Method));
    zeroBytes(holder, sizeof(Method));
    holder->owner = iface;
    holder->codeOffset = slot;
    ifaceCalls.push(holder);
}

#define ARC_HELPER_NAME(name) #name,
static const char* const kHelperNames[] = {ARC_HELPERS(ARC_HELPER_NAME)};
#undef ARC_HELPER_NAME

uint32_t runtimeSymbol(const char* name)
{
    for (uint32_t i = 0; i < sizeof(kHelperNames) / sizeof(kHelperNames[0]); ++i)
        if (sameText(kHelperNames[i], name))
            return gamePointer(mapRuntime(gWorld->map, "arc_helpers") + i * gWorld->target->pointerSize);
    uint32_t* v = (uint32_t*)gWorld->map.runtime.get(name);
    return v ? *v : 0;
}

static uint32_t getRt(Runtime& rt, World& w, const char* name)
{
    uint32_t v = runtimeSymbol(name);
    if (!v)
        fail("the game has no runtime symbol", name);
    return v;
}

void initRuntime(Compiler& c)
{
    World& w = *c.w;
    Runtime& r = c.rt;
    r.newObj = getRt(r, w, "arc_new");
    r.newArr = getRt(r, w, "arc_newarr");
    r.castClass = getRt(r, w, "arc_castclass");
    r.isInst = getRt(r, w, "arc_isinst");
    r.iface = getRt(r, w, "arc_iface");
    r.box = getRt(r, w, "rt_box");
    r.unbox = getRt(r, w, "rt_unbox_check");
    r.throwKind = getRt(r, w, "arc_throw");
    r.throwObj = getRt(r, w, "rt_throw_obj");
    r.rethrow = getRt(r, w, "rt_rethrow");
    r.cctorRun = getRt(r, w, "rt_cctor_run");
    r.gcPoll = getRt(r, w, "rt_gc_poll");
    r.gcFlag = getRt(r, w, "rt_gc_flag");
    r.gcEnter = getRt(r, w, "gc_enter_native");
    r.gcLeave = getRt(r, w, "gc_leave_native");
    r.cardTable = getRt(r, w, "rt_card_biased");
    r.wbRange = getRt(r, w, "arc_wb_range");
    r.wbAny = getRt(r, w, "arc_wb_any");
    r.covariant = getRt(r, w, "arc_covariant");
    r.memCopy = getRt(r, w, "arc_memcpy");
    r.memZero = getRt(r, w, "arc_memzero");
    r.divI4 = getRt(r, w, "arc_div_i4");
    r.remI4 = getRt(r, w, "arc_rem_i4");
    r.divU4 = getRt(r, w, "arc_div_u4");
    r.remU4 = getRt(r, w, "arc_rem_u4");
    r.divI8 = getRt(r, w, "arc_div_i8");
    r.remI8 = getRt(r, w, "arc_rem_i8");
    r.divU8 = getRt(r, w, "arc_div_u8");
    r.remU8 = getRt(r, w, "arc_rem_u8");
    r.mulI8 = getRt(r, w, "arc_mul_i8");
    r.shlI8 = getRt(r, w, "arc_shl_i8");
    r.shrI8 = getRt(r, w, "arc_shr_i8");
    r.shrU8 = getRt(r, w, "arc_shr_u8");
    r.d2i4 = getRt(r, w, "arc_d2i4");
    r.d2u4 = getRt(r, w, "arc_d2u4");
    r.d2i8 = getRt(r, w, "arc_d2i8");
    r.d2u8 = getRt(r, w, "arc_d2u8");
    r.i8ToR8 = getRt(r, w, "arc_i8_to_r8");
    r.u8ToR8 = getRt(r, w, "arc_u8_to_r8");
    r.fmod = getRt(r, w, "arc_fmod");
    r.fmodf = getRt(r, w, "arc_fmodf");
    r.ovf = getRt(r, w, "arc_ovf");
    r.addOvfI8 = getRt(r, w, "arc_add_ovf_i8");
    r.addOvfU8 = getRt(r, w, "arc_add_ovf_u8");
    r.subOvfI8 = getRt(r, w, "arc_sub_ovf_i8");
    r.subOvfU8 = getRt(r, w, "arc_sub_ovf_u8");
    r.mulOvfI8 = getRt(r, w, "arc_mul_ovf_i8");
    r.mulOvfU8 = getRt(r, w, "arc_mul_ovf_u8");
    r.d2i8Ovf = getRt(r, w, "arc_d2i8_ovf");
    r.d2u8Ovf = getRt(r, w, "arc_d2u8_ovf");
    r.mdNew = getRt(r, w, "arc_md_new");
    r.mdAddr = getRt(r, w, "arc_md_addr");
    r.arrayCopy = getRt(r, w, "arc_array_copy5");
    r.arrayClear = getRt(r, w, "arc_array_clear");
    r.typeFor = getRt(r, w, "arc_type_for");
    r.objHash = getRt(r, w, "arc_obj_hash");
    r.stubFail = getRt(r, w, "arc_stub_fail");
    r.localloc = getRt(r, w, "arc_localloc");
    r.tryTop = mapLayout(w.map, "rtthread_trytop");
    r.curEx = mapLayout(w.map, "rtthread_curex");
    r.tls = mapLayout(w.map, "rtthread_tls");
    r.tlsRaw = mapLayout(w.map, "rtthread_tlsraw");
    r.delegateTarget = mapLayout(w.map, "delegate_target");
    r.delegateFn = mapLayout(w.map, "delegate_fn");
    r.delegateList = mapLayout(w.map, "delegate_list");
    r.delegateSize = mapLayout(w.map, "delegate_size");
    r.stringLength = mapLayout(w.map, "string_length");
    r.stringChars = mapLayout(w.map, "string_chars");
    r.rtString = getRt(r, w, "RT_T_String");
    r.rtArray = getRt(r, w, "RT_T_Array");
    const Target& target = *w.target;
    r.vtArray = gamePointer(r.rtArray + target.rt.vtable);
    r.rtObject = getRt(r, w, "RT_T_Object");
    if (mapLayout(w.map, "rttry_size") != target.tryFrameSize || mapLayout(w.map, "rttype_size") != target.rt.size || mapLayout(w.map, "stack_align") != (1u << 20))
        fail("the game's runtime layout does not match this compiler");
}

static Type* typeFromKey(const char*& p);

static Assembly* asmById(const char* id, uint32_t n)
{
    World* w = gWorld;
    if (n == 1 && id[0] == 'G')
        return w->game;
    if (n == 1 && id[0] == 'C')
        return w->core;
    for (uint32_t i = 0; i < w->framework.count; ++i)
        if (textLen(w->framework[i]->id) == n && sameBytes(w->framework[i]->id, id, n))
            return w->framework[i];
    for (uint32_t i = 0; i < w->mods.count; ++i)
        if (textLen(w->mods[i]->id) == n && sameBytes(w->mods[i]->id, id, n))
            return w->mods[i];
    fail("arcmap key names an unknown assembly");
}

static uint32_t hexOf(const char* p, uint32_t n)
{
    uint32_t v = 0;
    for (uint32_t i = 0; i < n; ++i)
    {
        char c = p[i];
        v = v * 16 + (uint32_t)(c >= '0' && c <= '9' ? c - '0' : c - 'a' + 10);
    }
    return v;
}

static Type* typeFromKey(const char*& p)
{
    if (p[0] == 'o' && p[1] == 'p' && p[2] == 'e' && p[3] == 'n' && p[4] == ':')
        p += 5;
    const char* start = p;
    while (*p && *p != '<' && *p != ',' && *p != '>' && *p != '[' && *p != '&' && *p != ':')
        ++p;
    uint32_t n = (uint32_t)(p - start);
    Type* t = 0;
    static const char* const kPrims[pNone] = {"void", "bool", "char", "i1", "u1", "i2", "u2", "i4", "u4", "i8", "u8", "r4", "r8", "ni", "nu"};
    for (int i = 0; i < pNone && !t; ++i)
        if (textLen(kPrims[i]) == n && sameBytes(kPrims[i], start, n))
            t = primType((Prim)i);
    if (!t && n >= 2 && start[0] == '!')
        fail("arcmap key with an open generic argument");
    Type* args[32];
    uint32_t argCount = 0;
    if (*p == '<')
    {
        ++p;
        for (;;)
        {
            if (argCount >= 32)
                fail("too many generic arguments in an arcmap key");
            args[argCount++] = typeFromKey(p);
            if (*p == ',')
            {
                ++p;
                continue;
            }
            if (*p != '>')
                fail("bad generic argument list in an arcmap key");
            ++p;
            break;
        }
    }
    if (!t)
    {
        if (n < 8)
            fail("bad type key in the arcmap");
        Assembly* a = asmById(start, n - 7);
        uint32_t token = hexOf(start + n - 7, 7);
        t = typeFromDef(a, token & 0xFFFFFF, args, argCount);
    }
    for (;;)
    {
        if (p[0] == '[' && p[1] == ']')
        {
            t = arrayOf(t);
            p += 2;
        }
        else if (p[0] == '[')
        {
            uint32_t rank = 0;
            ++p;
            while (*p >= '0' && *p <= '9')
                rank = rank * 10 + (uint32_t)(*p++ - '0');
            if (*p++ != ']')
                fail("bad array rank in an arcmap key");
            t = mdArrayOf(t, rank);
        }
        else if (*p == '&')
        {
            t = byRefOf(t);
            ++p;
        }
        else
            return t;
    }
}

static Method* methodFromKey(const char* key)
{
    const char* p = key;
    Type* owner = typeFromKey(p);
    if (p[0] != ':' || p[1] != ':')
        fail("bad method key in the arcmap:", key);
    p += 2;
    const char* tok = p;
    while (*p && *p != '<')
        ++p;
    uint32_t token = hexOf(tok, (uint32_t)(p - tok));
    Type* margs[32];
    uint32_t margCount = 0;
    if (*p == '<')
    {
        ++p;
        for (;;)
        {
            margs[margCount++] = typeFromKey(p);
            if (*p == ',')
            {
                ++p;
                continue;
            }
            ++p;
            break;
        }
    }
    if (owner->kind != kClass && owner->kind != kValue)
        fail("method key owner is not a class:", key);
    return methodFromDef(owner, token & 0xFFFFFF, margs, margCount);
}

static uint32_t genericCount(Assembly* a, uint32_t owner)
{
    uint32_t n = 0;
    for (uint32_t k = 1; k <= a->rows[tGenericParam]; ++k)
        if (a->col(tGenericParam, k, 2) == owner)
            ++n;
    return n;
}

static void markReplace(Compiler& c, Method* m, Vec<Method*>& work);

static void replaceInstantiations(Compiler& c, uint32_t ownerRow, uint32_t methodRow, Vec<Method*>& work)
{
    Text owner;
    owner.add("G");
    owner.addHex(0x02000000 | ownerRow, 0);
    Text method;
    method.add("::");
    method.addHex(0x06000000 | methodRow, 0);
    ArcMap& map = gWorld->map;
    for (uint32_t i = 0; i < map.methodList.count; ++i)
    {
        const char* key = map.methodList[i]->key;
        if (!sameBytes(key, owner.data, owner.length) || (key[owner.length] != '<' && key[owner.length] != ':'))
            continue;
        const char* sep = key + owner.length;
        while (*sep && !(sep[0] == ':' && sep[1] == ':'))
            ++sep;
        if (!sameBytes(sep, method.data, method.length) || (sep[method.length] && sep[method.length] != '<'))
            continue;
        markReplace(c, methodFromKey(key), work);
    }
}

static void markReplace(Compiler& c, Method* m, Vec<Method*>& work)
{
    if (m->replace)
        return;
    m->replace = true;
    c.enqueue(m);
    work.push(m);
}

static Vec<Type*>* sGameInstantiated;

static Vec<Type*>& gameInstantiated()
{
    if (sGameInstantiated)
        return *sGameInstantiated;
    sGameInstantiated = (Vec<Type*>*)alloc(sizeof(Vec<Type*>));
    *sGameInstantiated = Vec<Type*>();
    Map& types = gWorld->map.types;
    for (uint32_t i = 0; i < types.capacity; ++i)
    {
        Map::Slot& s = types.slots[i];
        if (!s.key)
            continue;
        MapType* mt = (MapType*)s.value;
        if (!(mt->flags & mtInstantiated) || !mt->vt)
            continue;
        const char* p = s.key;
        Type* t = typeFromKey(p);
        if (t->kind == kPrim)
            t = holderOf(t->prim);
        if (sameText(t->key, s.key))
            sGameInstantiated->push(t);
    }
    return *sGameInstantiated;
}

static Vec<Type*>* sGameArrays;

static Vec<Type*>& gameArrays()
{
    if (sGameArrays)
        return *sGameArrays;
    sGameArrays = (Vec<Type*>*)alloc(sizeof(Vec<Type*>));
    *sGameArrays = Vec<Type*>();
    Map& arrays = gWorld->map.arrays;
    for (uint32_t i = 0; i < arrays.capacity; ++i)
    {
        Map::Slot& s = arrays.slots[i];
        if (!s.key || !*(uint32_t*)s.value)
            continue;
        const char* p = s.key;
        sGameArrays->push(arrayOf(typeFromKey(p)));
    }
    return *sGameArrays;
}

static Map sThunks;

static uint32_t thunkFor(Compiler& c, Method* m, bool* viaC1, Method** target)
{
    *target = m;
    bool v = false;
    uint32_t addr = methodCallAddr(c, m, &v);
    if (m->owner->kind != kValue || m->isStatic)
    {
        *viaC1 = v;
        return addr;
    }
    uint32_t* found = (uint32_t*)sThunks.get(m->key);
    if (found)
    {
        *viaC1 = false;
        *target = 0;
        return *found;
    }
    uint32_t at = c.out.code.count * 4;
    const Target& t = *c.w->target;
    t.thunk(c, t.returnsByAddress(m->ret), v ? 0 : addr, v ? m : 0);
    uint32_t* boxedAddr = (uint32_t*)alloc(4, 4);
    *boxedAddr = c.out.textBase + at;
    sThunks.put(m->key, boxedAddr);
    *viaC1 = false;
    *target = 0;
    return *boxedAddr;
}

static void fillWord(Compiler& c, uint32_t dataOffset, Method* m)
{
    if (!m || m->isAbstract)
        return;
    bool viaC1 = false;
    Method* target;
    uint32_t addr = thunkFor(c, m, &viaC1, &target);
    c.dataAddr(dataOffset, viaC1 ? 0 : addr, viaC1 ? target : 0);
}

static void patchWordMethod(Compiler& c, uint32_t addr, Method* m)
{
    bool viaC1 = false;
    Method* target;
    uint32_t value = thunkFor(c, m, &viaC1, &target);
    c.out.patches.push(Patch{addr, viaC1 ? 0 : value, viaC1 ? target : 0, false, true});
}

struct TableRef
{
    Type* type;
    Type* iface;
    Type* source;
    uint32_t at;
    uint32_t size;
};

static Vec<Type*> sVtTypes;
static Vec<TableRef> sTables;
static IntMap sFilled;
static Map sGameTables;

static bool wantedKey(const Map& m, const char* key, uint32_t slot)
{
    Text k;
    k.add(key);
    k.addChar('#');
    k.addU32(slot);
    return m.get(k.data) != 0;
}

static bool slotLive(Compiler& c, Type* t, uint32_t slot)
{
    for (Type* x = t; x; x = baseOf(x))
        if (mapHasSlot(c.w->map.calledSlots, x->key, slot) || wantedKey(c.slotWanted, x->key, slot))
            return true;
    return false;
}

static bool ifaceLive(Compiler& c, Type* iface, uint32_t slot)
{
    return mapHasSlot(c.w->map.calledIface, iface->key, slot) || wantedKey(c.ifaceWanted, iface->key, slot);
}

static bool claim(uint32_t dataOffset)
{
    if (sFilled.get(dataOffset + 1))
        return false;
    sFilled.put(dataOffset + 1, (void*)1);
    return true;
}

static void fillVtSlot(Compiler& c, Type* t, uint32_t slot)
{
    Vec<SlotInfo>& slots = slotsOf(t);
    if (slot >= slots.count || slots[slot].isAbstract)
        return;
    uint32_t off = (uint32_t)t->vtData + slot * c.w->target->pointerSize;
    if (claim(off))
        fillWord(c, off, slots[slot].decl);
}

static uint32_t ifaceMethodCount(Type* iface)
{
    Assembly* a = iface->asmb;
    return a->typeMethodEnd(iface->row) - a->typeMethodStart(iface->row);
}

static Method* arrayImpl(Type* array, Type* iface, Method* decl)
{
    Type* elem = iface->argCount ? iface->args[0] : array->elem;
    Type* helper = findGeneric("ConsolesForever.Core", "T3SzArray`1", &elem, 1);
    return findMethodByName(helper, decl->name, decl->paramCount + 1);
}

static void fillTableSlot(Compiler& c, const TableRef& r, uint32_t slot)
{
    if (slot >= r.size)
        return;
    uint32_t off = r.at + slot * c.w->target->pointerSize;
    if (!claim(off))
        return;
    Assembly* a = r.source->asmb;
    uint32_t row = a->typeMethodStart(r.source->row) + slot;
    if (a->col(tMethodDef, row, 2) & 0x10)
        return;
    Blob b = a->blob(a->col(tMethodDef, row, 4));
    SigReader sr{b.at, b.at + b.size};
    if (sr.byte() & 0x10)
        return;
    Method* decl = methodFromDef(r.source, row, 0, 0);
    Method* impl = r.type->kind == kArray ? arrayImpl(r.type, r.iface, decl) : findInterfaceImpl(r.type, decl);
    if (impl && !impl->isAbstract)
        fillWord(c, off, impl);
}

static uint32_t buildVtable(Compiler& c, Type* t)
{
    Vec<SlotInfo>& slots = slotsOf(t);
    uint32_t n = slots.count ? slots.count : 1;
    uint32_t pointer = c.w->target->pointerSize;
    uint32_t at = c.dataAlloc(n * pointer, pointer);
    t->vtData = (int32_t)at;
    sVtTypes.push(t);
    for (uint32_t i = 0; i < slots.count; ++i)
        if (slotLive(c, t, i))
            fillVtSlot(c, t, i);
    return at;
}

static uint32_t buildIfaceTable(Compiler& c, Type* t, Type* iface, Type* source)
{
    uint32_t n = ifaceMethodCount(iface);
    uint32_t pointer = c.w->target->pointerSize;
    uint32_t at = c.dataAlloc((n ? n : 1) * pointer, pointer);
    sTables.push(TableRef{t, iface, source, at, n});
    TableRef r = sTables.back();
    for (uint32_t s = 0; s < n; ++s)
        if (ifaceLive(c, iface, s))
            fillTableSlot(c, r, s);
    return at;
}

static void collectRefs(Type* t, uint32_t base, Vec<uint32_t>& refs)
{
    for (Type* x = t; x; x = x->kind == kValue ? 0 : baseOf(x))
    {
        requireLayout(x);
        for (uint32_t i = 0; i < x->fields.count; ++i)
        {
            Field* f = x->fields[i];
            if (f->isStatic)
                continue;
            if (isRef(f->type))
                refs.push(base + f->offset);
            else if (f->type->kind == kValue)
                collectRefs(f->type, base + f->offset, refs);
        }
    }
}

struct IfaceHolder
{
    Type* type;
    Vec<Type*> ifaces;
    Vec<uint32_t> tables;
};

static Vec<IfaceHolder*> sHolders;
static Vec<Type*> sVariantIfaces;

static void addIface(Compiler& c, IfaceHolder& h, Type* iface)
{
    for (uint32_t i = 0; i < h.ifaces.count; ++i)
        if (h.ifaces[i] == iface)
            return;
    Type* source = ifaceSource(h.type, iface);
    if (!source)
        return;
    c.rtOf(iface);
    h.ifaces.push(iface);
    h.tables.push(buildIfaceTable(c, h.type, iface, source));
}

static void addHolder(Compiler& c, Type* t)
{
    IfaceHolder* h = (IfaceHolder*)alloc(sizeof(IfaceHolder));
    *h = IfaceHolder();
    h->type = t;
    sHolders.push(h);
    Vec<Type*>& declared = interfacesOf(t);
    for (uint32_t i = 0; i < declared.count; ++i)
        addIface(c, *h, declared[i]);
    for (uint32_t i = 0; i < sVariantIfaces.count; ++i)
        addIface(c, *h, sVariantIfaces[i]);
}

static void addVariantIface(Compiler& c, Type* iface)
{
    sVariantIfaces.push(iface);
    for (uint32_t i = 0; i < sHolders.count; ++i)
        addIface(c, *sHolders[i], iface);
}

static void useGameIfaces(Compiler& c)
{
    Map& called = c.w->map.calledIface;
    for (uint32_t i = 0; i < called.capacity; ++i)
    {
        if (!called.slots[i].key)
            continue;
        const char* p = called.slots[i].key;
        Type* t = typeFromKey(p);
        if (isVariantIface(t))
            c.rtOf(t);
    }
}

static void emitHolder(Compiler& c, const IfaceHolder& h)
{
    const RtLayout& rl = c.w->target->rt;
    uint32_t pointer = c.w->target->pointerSize;
    uint32_t count = h.ifaces.count;
    uint32_t maps = 0, all = 0;
    if (count)
    {
        uint32_t mapAt = c.dataAlloc(count * 2 * pointer, pointer);
        uint32_t allAt = c.dataAlloc(count * pointer, pointer);
        for (uint32_t i = 0; i < count; ++i)
        {
            uint32_t rt = c.rtOf(h.ifaces[i]);
            c.dataAddr(mapAt + i * 2 * pointer, rt, 0);
            c.dataAddr(mapAt + (i * 2 + 1) * pointer, c.out.dataBase + h.tables[i], 0);
            c.dataAddr(allAt + i * pointer, rt, 0);
        }
        maps = c.out.dataBase + mapAt;
        all = c.out.dataBase + allAt;
    }
    if (h.type->rtData >= 0)
    {
        uint32_t at = (uint32_t)h.type->rtData;
        c.dataWord(at + rl.ifaceCount, count);
        c.dataWord(at + rl.allCount, count);
        if (!count)
            return;
        c.dataAddr(at + rl.ifaces, maps, 0);
        c.dataAddr(at + rl.all, all, 0);
        return;
    }
    uint32_t rt = h.type->rtAddr;
    c.out.patches.push(Patch{rt + rl.ifaceCount, count, 0, false, false});
    c.out.patches.push(Patch{rt + rl.allCount, count, 0, false, false});
    if (!count)
        return;
    c.out.patches.push(Patch{rt + rl.ifaces, maps, 0, false, true});
    c.out.patches.push(Patch{rt + rl.all, all, 0, false, true});
}

static void fillOwnedRt(Compiler& c, Type* t)
{
    const RtLayout& rl = c.w->target->rt;
    uint32_t at = (uint32_t)t->rtData;
    if (t->kind == kArray)
    {
        Type* e = t->elem;
        c.dataAddr(at + rl.base, c.rt.rtArray, 0);
        if (e->kind == kClass || e->kind == kArray)
            c.dataAddr(at + rl.elem, c.rtOf(e), 0);
        c.dataWord(at + rl.elemSize, valueSize(e));
        c.dataAddr(at + rl.vtable, c.rt.vtArray, 0);
        uint32_t flags = 2;
        if (isRef(e))
            flags |= 4;
        else if (e->kind == kValue && containsRefs(e))
        {
            flags |= 8;
            Vec<uint32_t> refs;
            collectRefs(e, 0, refs);
            uint32_t ra = c.dataAlloc(refs.count * 4, 4);
            for (uint32_t i = 0; i < refs.count; ++i)
                c.dataWord(ra + i * 4, refs[i]);
            c.dataWord(at + rl.refCount, refs.count);
            c.dataAddr(at + rl.refs, c.out.dataBase + ra, 0);
        }
        else
            flags |= 1;
        c.dataWord(at + rl.flags, flags);
        c.dataAddr(at + rl.name, c.dataText(t->key), 0);
        addHolder(c, t);
        return;
    }
    requireLayout(t);
    Type* b = t->kind == kClass ? baseOf(t) : 0;
    if (b && !t->isInterface)
        c.dataAddr(at + rl.base, c.rtOf(b), 0);
    else if (t->kind == kValue)
        c.dataAddr(at + rl.base, c.rtOf(c.w->valueType), 0);
    Vec<uint32_t> refs;
    if (!t->isInterface)
        collectRefs(t, t->kind == kValue ? kBoxData : 0, refs);
    uint32_t flags = (refs.count == 0 ? 1 : 0) | (t->isInterface ? 16 : 0) | (t->kind == kValue ? 32 : 0);
    c.dataWord(at + rl.flags, flags);
    c.dataWord(at + rl.instance, t->isInterface ? 0 : t->kind == kValue ? kBoxData + t->size : t->size);
    if (refs.count)
    {
        uint32_t ra = c.dataAlloc(refs.count * 4, 4);
        for (uint32_t i = 0; i < refs.count; ++i)
            c.dataWord(ra + i * 4, refs[i]);
        c.dataWord(at + rl.refCount, refs.count);
        c.dataAddr(at + rl.refs, c.out.dataBase + ra, 0);
    }
    c.dataAddr(at + rl.name, c.dataText(t->fullName ? t->fullName : t->key), 0);
}

static void completeInstantiated(Compiler& c, Type* t)
{
    if (t->emitted)
        return;
    t->emitted = true;
    if (t->isInterface || t->kind == kArray)
        return;
    bool owned = t->rtData >= 0;
    if (!owned && t->known && t->known->vt)
        return;
    c.rtOf(t);
    owned = t->rtData >= 0;
    uint32_t vt = buildVtable(c, t);
    addHolder(c, t);
    if (owned)
        c.dataAddr((uint32_t)t->rtData + c.w->target->rt.vtable, c.out.dataBase + vt, 0);
    else
        c.out.patches.push(Patch{t->rtAddr + c.w->target->rt.vtable, c.out.dataBase + vt, 0, false, true});
}

static Map sSlotDone;

static void fillGameSlots(Compiler& c, Type* owner, uint32_t slot)
{
    Vec<Type*>& inst = gameInstantiated();
    for (uint32_t i = 0; i < inst.count; ++i)
    {
        Type* s = inst[i];
        if (!derivesFrom(s, owner))
            continue;
        Text key;
        key.add(s->key);
        key.addChar('#');
        key.addU32(slot);
        if (sSlotDone.get(key.data))
            continue;
        sSlotDone.put(key.intern(), s);
        Vec<SlotInfo>& slots = slotsOf(s);
        if (slot >= slots.count || slots[slot].isAbstract)
            continue;
        if ((int32_t)slot >= s->known->slots && s->known->slots >= 0)
            fail("vtable slot beyond the game's table for", s->key);
        uint32_t addr = s->known->vt + slot * c.w->target->pointerSize;
        if (gamePointer(addr))
            continue;
        patchWordMethod(c, addr, slots[slot].decl);
    }
}

static uint32_t gameTableSize(Compiler& c, Type* iface)
{
    Vec<uint32_t>* called = (Vec<uint32_t>*)c.w->map.calledIface.get(iface->key);
    uint32_t size = 0;
    if (called)
        for (uint32_t i = 0; i < called->count; ++i)
            if ((*called)[i] + 1 > size)
                size = (*called)[i] + 1;
    return size;
}

struct GameIfaces
{
    uint32_t rt;
    uint32_t known;
    uint32_t listed;
    Vec<uint32_t> ifaces;
    Vec<uint32_t> tables;
    Vec<uint32_t> all;
};

static Vec<GameIfaces*> sGameIfaces;
static IntMap sGameIfacesByRt;

static GameIfaces& gameIfacesOf(uint32_t rt)
{
    GameIfaces* g = (GameIfaces*)sGameIfacesByRt.get(rt);
    if (g)
        return *g;
    g = (GameIfaces*)alloc(sizeof(GameIfaces));
    *g = GameIfaces();
    g->rt = rt;
    const RtLayout& rl = gWorld->target->rt;
    uint32_t pointer = gWorld->target->pointerSize;
    g->known = gameInt(rt + rl.ifaceCount);
    g->listed = gameInt(rt + rl.allCount);
    uint32_t maps = g->known ? gamePointer(rt + rl.ifaces) : 0;
    uint32_t all = g->listed ? gamePointer(rt + rl.all) : 0;
    for (uint32_t i = 0; i < g->known; ++i)
    {
        g->ifaces.push(gamePointer(maps + i * 2 * pointer));
        g->tables.push(gamePointer(maps + (i * 2 + 1) * pointer));
    }
    for (uint32_t i = 0; i < g->listed; ++i)
        g->all.push(gamePointer(all + i * pointer));
    sGameIfaces.push(g);
    sGameIfacesByRt.put(rt, g);
    return *g;
}

static int32_t indexOf(const Vec<uint32_t>& values, uint32_t value)
{
    for (uint32_t i = 0; i < values.count; ++i)
        if (values[i] == value)
            return (int32_t)i;
    return -1;
}

static void patchGameIfaces(Compiler& c)
{
    const RtLayout& rl = c.w->target->rt;
    uint32_t pointer = c.w->target->pointerSize;
    for (uint32_t i = 0; i < sGameIfaces.count; ++i)
    {
        const GameIfaces& g = *sGameIfaces[i];
        if (g.ifaces.count == g.known)
        {
            uint32_t maps = g.known ? gamePointer(g.rt + rl.ifaces) : 0;
            for (uint32_t k = 0; k < g.known; ++k)
                if (g.tables[k] != gamePointer(maps + (k * 2 + 1) * pointer))
                    c.out.patches.push(Patch{maps + (k * 2 + 1) * pointer, g.tables[k], 0, false, true});
        }
        else
        {
            uint32_t at = c.dataAlloc(g.ifaces.count * 2 * pointer, pointer);
            for (uint32_t k = 0; k < g.ifaces.count; ++k)
            {
                c.dataAddr(at + k * 2 * pointer, g.ifaces[k], 0);
                c.dataAddr(at + (k * 2 + 1) * pointer, g.tables[k], 0);
            }
            c.out.patches.push(Patch{g.rt + rl.ifaceCount, g.ifaces.count, 0, false, false});
            c.out.patches.push(Patch{g.rt + rl.ifaces, c.out.dataBase + at, 0, false, true});
        }
        if (g.all.count == g.listed)
            continue;
        uint32_t allAt = c.dataAlloc(g.all.count * pointer, pointer);
        for (uint32_t k = 0; k < g.all.count; ++k)
            c.dataAddr(allAt + k * pointer, g.all[k], 0);
        c.out.patches.push(Patch{g.rt + rl.allCount, g.all.count, 0, false, false});
        c.out.patches.push(Patch{g.rt + rl.all, c.out.dataBase + allAt, 0, false, true});
    }
}

static void fillGameIface(Compiler& c, const Vec<Type*>& inst, Type* iface, uint32_t slot)
{
    uint32_t pointer = c.w->target->pointerSize;
    for (uint32_t i = 0; i < inst.count; ++i)
    {
        Type* s = inst[i];
        Type* source = ifaceSource(s, iface);
        if (!source)
            continue;
        Text key;
        key.add(s->key);
        key.addChar('|');
        key.add(iface->key);
        uint32_t* existing = (uint32_t*)sGameTables.get(key.data);
        if (existing)
        {
            fillTableSlot(c, sTables[*existing], slot);
            continue;
        }
        GameIfaces& g = gameIfacesOf(c.rtOf(s));
        uint32_t ifaceRt = c.rtOf(iface);
        int32_t found = indexOf(g.ifaces, ifaceRt);
        uint32_t oldSize = found >= 0 ? gameTableSize(c, iface) : 0;
        uint32_t oldTable = found >= 0 ? g.tables[(uint32_t)found] : 0;
        if (found >= 0 && slot < oldSize && gamePointer(oldTable + slot * pointer))
            continue;
        uint32_t size = ifaceMethodCount(iface);
        uint32_t at = c.dataAlloc((size ? size : 1) * pointer, pointer);
        for (uint32_t k = 0; k < oldSize && k < size; ++k)
        {
            uint32_t method = gamePointer(oldTable + k * pointer);
            if (method && claim(at + k * pointer))
                c.dataAddr(at + k * pointer, method, 0);
        }
        uint32_t* index = (uint32_t*)alloc(4, 4);
        *index = sTables.count;
        sTables.push(TableRef{s, iface, source, at, size});
        sGameTables.put(key.intern(), index);
        fillTableSlot(c, sTables[*index], slot);
        uint32_t table = c.out.dataBase + at;
        if (found >= 0)
        {
            g.tables[(uint32_t)found] = table;
            continue;
        }
        g.ifaces.push(ifaceRt);
        g.tables.push(table);
        if (indexOf(g.all, ifaceRt) < 0)
            g.all.push(ifaceRt);
    }
}

static uint32_t sSlotsSeen, sIfacesSeen, sOwnedSeen, sInstSeen, sUsedSeen;

void finishTypes(Compiler& c)
{
    for (;;)
    {
        bool changed = false;
        while (sInstSeen < c.instantiated.count)
        {
            completeInstantiated(c, c.instantiated[sInstSeen++]);
            changed = true;
        }
        while (sSlotsSeen < c.slotCalls.count)
        {
            Method* h = c.slotCalls[sSlotsSeen++];
            fillGameSlots(c, h->owner, h->codeOffset);
            for (uint32_t i = 0; i < sVtTypes.count; ++i)
                if (derivesFrom(sVtTypes[i], h->owner))
                    fillVtSlot(c, sVtTypes[i], h->codeOffset);
            changed = true;
        }
        while (sIfacesSeen < c.ifaceCalls.count)
        {
            Method* h = c.ifaceCalls[sIfacesSeen++];
            for (uint32_t i = 0; i < sTables.count; ++i)
                if (sTables[i].iface == h->owner)
                    fillTableSlot(c, sTables[i], h->codeOffset);
            fillGameIface(c, gameInstantiated(), h->owner, h->codeOffset);
            if (isVariantIface(h->owner))
                fillGameIface(c, gameArrays(), h->owner, h->codeOffset);
            changed = true;
        }
        while (sOwnedSeen < c.ownedTypes.count)
        {
            fillOwnedRt(c, c.ownedTypes[sOwnedSeen++]);
            changed = true;
        }
        while (sUsedSeen < c.usedIfaces.count)
        {
            addVariantIface(c, c.usedIfaces[sUsedSeen++]);
            changed = true;
        }
        if (!changed)
            return;
    }
}

static uint32_t methodAddress(Compiler& c, Method* m, uint32_t addr)
{
    if (!m)
        return addr;
    if (m->compileIndex < 0)
        fail("reference to a method that was never compiled:", m->key);
    return c.out.textBase + m->codeOffset;
}

static uint32_t farStub(Compiler& c, uint32_t target, Vec<uint32_t>& targets, Vec<uint32_t>& offsets)
{
    for (uint32_t i = 0; i < targets.count; ++i)
        if (targets[i] == target)
            return offsets[i];
    const Target& t = *c.w->target;
    if (!t.farJumpWords)
        fail("call target out of branch range");
    uint32_t at = c.out.code.count * 4;
    for (uint32_t i = 0; i < t.farJumpWords; ++i)
        c.out.code.push(t.emptyWord());
    t.farJump(c, at, target, 0);
    targets.push(target);
    offsets.push(at);
    return at;
}

static void linkCode(Compiler& c, Vec<Link>& links)
{
    const Target& t = *c.w->target;
    Vec<uint32_t> stubTargets;
    Vec<uint32_t> stubOffsets;
    for (uint32_t i = 0; i < c.out.codeFix.count; ++i)
    {
        Fix f = c.out.codeFix[i];
        uint32_t target = methodAddress(c, f.method, f.addr);
        uint32_t here = sImage->place(c.out.textBase + f.at);
        if (f.kind == fxCall)
        {
            if (!t.canJump(here, sImage->place(target)))
                target = c.out.textBase + farStub(c, target, stubTargets, stubOffsets);
            if (!t.canJump(here, sImage->place(target)))
                fail("call target out of branch range");
        }
        else
            links.push(Link{here, f.kind, target});
        c.out.code[f.at / 4] = t.link(c.out.code[f.at / 4], f.kind, here, sImage->place(target));
    }
}

static void linkData(Compiler& c, Vec<Link>& links)
{
    for (uint32_t i = 0; i < c.out.dataFix.count; ++i)
    {
        const Fix& f = c.out.dataFix[i];
        uint32_t target = methodAddress(c, f.method, f.addr);
        if (!target)
            continue;
        target = sImage->place(target);
        c.w->target->putPointer(c.out.data.items + f.at, target);
        links.push(Link{c.out.dataBase + f.at, fxPointer, target});
    }
}

static void trace(const C1Input& in, const char* stage)
{
    if (in.trace)
        in.trace(stage, gArena->used);
}

static Type* unfinishedModType()
{
    for (UnfinishedType* u = gWorld ? gWorld->unfinished : 0; u; u = u->outer)
        if (u->type->asmb && u->type->asmb->isMod)
            return u->type;
    return 0;
}

static bool startsWith(const char* text, const char* start)
{
    while (*start)
        if (*text++ != *start++)
            return false;
    return true;
}

static bool usesOnlyLibraries(const Assembly& a)
{
    for (uint32_t i = 1; i <= a.rows[tAssemblyRef]; ++i)
    {
        const char* name = a.str(a.col(tAssemblyRef, i, 6));
        if (startsWith(name, "Arc.") || startsWith(name, "ConsolesForever"))
            return false;
    }
    return true;
}

static bool isForLibrary(Method* m)
{
    if (m->replace)
        return false;
    while (m && !m->asmb->isMod)
        m = m->requestedBy;
    return m && m->asmb->isLibrary;
}

#if defined(_MSC_VER)
__declspec(noinline)
#else
__attribute__((noinline))
#endif
static bool tryCompile(Compiler& c, Method* m)
{
    if (C1_JUMP_POINT(sMethodJump))
    {
        sCanSkipMethod = false;
        return false;
    }
    sCanSkipMethod = isForLibrary(m);
    compileMethod(c, m);
    sCanSkipMethod = false;
    return true;
}

static void skipMethod(Compiler& c, Method* m)
{
    if (c.diagnostics)
        c.diagnostics->skipped(m, sOut->error);
    sOut->error[0] = 0;
    compileUnavailable(c, m);
}

static void reportProgress(const C1Input& in, const Compiler& c)
{
    const uint32_t kMethodsPerReport = 16;
    uint32_t done = c.queue.count;
    if (!in.progress || (done % kMethodsPerReport && done != c.queued))
        return;
    in.progress(in.progressContext, done, c.queued, sCompiling->builtFor);
}

static int run(const C1Input& in, C1Output& out)
{
    uint64_t t0 = in.ticks();
    World* w = (World*)alloc(sizeof(World));
    zeroBytes(w, sizeof(World));
    gWorld = w;
    sImage = openImage(in.program, in.programSize, in.inflate);
    w->target = &sImage->target();
    parseArcMap(w->map, in.map, in.mapSize);
    trace(in, "arcmap");
    Assembly* game = (Assembly*)alloc(sizeof(Assembly));
    loadAssembly(*game, "game", in.game, in.gameSize);
    game->id = "G";
    game->isGame = true;
    w->game = game;
    Assembly* core = (Assembly*)alloc(sizeof(Assembly));
    loadAssembly(*core, "corelib", in.core, in.coreSize);
    core->id = "C";
    w->core = core;
    for (uint32_t i = 0; i < in.frameworkCount; ++i)
    {
        const char* id = 0;
        for (uint32_t k = 0; k < w->map.asmFiles.count; ++k)
            if (sameText(w->map.asmFiles[k], in.frameworkNames[i]))
                id = w->map.asmIds[k];
        if (!id || sameText(id, "C") || sameText(id, "G"))
            continue;
        Assembly* a = (Assembly*)alloc(sizeof(Assembly));
        loadAssembly(*a, in.frameworkNames[i], in.framework[i], in.frameworkSizes[i]);
        a->id = id;
        w->framework.push(a);
    }
    for (uint32_t i = 0; i < in.modCount; ++i)
    {
        Assembly* a = (Assembly*)alloc(sizeof(Assembly));
        Text name;
        name.add("mod");
        name.addU32(i);
        out.errorMod = static_cast<int32_t>(i);
        loadAssembly(*a, name.intern(), in.mods[i], in.modSizes[i]);
        out.errorMod = -1;
        Text id;
        id.add("M");
        id.addU32(i);
        a->id = id.intern();
        a->isMod = true;
        a->isLibrary = usesOnlyLibraries(*a);
        w->mods.push(a);
    }
    trace(in, "assemblies");
    initWorld(*w);
    trace(in, "world");
    for (uint32_t i = 0; i < w->map.types.capacity; ++i)
    {
        Map::Slot& s = w->map.types.slots[i];
        if (!s.key)
            continue;
        MapType* mt = (MapType*)s.value;
        if (mt->rt && !mt->vt && (mt->flags & mtInstantiated) && !(mt->flags & mtInterface))
            mt->vt = gamePointer(mt->rt + w->target->rt.vtable);
    }
    sGameInstantiated = 0;
    sThunks = Map();
    sSlotDone = Map();
    sVtTypes = Vec<Type*>();
    sTables = Vec<TableRef>();
    sFilled = IntMap();
    sGameTables = Map();
    sGameIfaces = Vec<GameIfaces*>();
    sGameIfacesByRt = IntMap();
    sHolders = Vec<IfaceHolder*>();
    sVariantIfaces = Vec<Type*>();
    sGameArrays = 0;
    sSlotsSeen = sIfacesSeen = sOwnedSeen = sInstSeen = sUsedSeen = 0;

    Compiler* c = (Compiler*)alloc(sizeof(Compiler));
    zeroBytes(c, sizeof(Compiler));
    c->w = w;
    c->diagnostics = in.diagnostics;
    c->out.textBase = sImage->textBase;
    c->out.dataBase = sImage->dataBase;
    initRuntime(*c);
    c->threadSlots = mapLayout(w->map, "tls_slots_used");
    c->threadBytes = mapLayout(w->map, "tls_raw_used");
    c->dataAlloc(16, 16);
    useGameIfaces(*c);

    Vec<Method*> work;
    for (uint32_t i = 0; i < in.changedCount; ++i)
    {
        uint32_t row = in.changed[i] & 0xFFFFFF;
        uint32_t ownerRow = game->methodOwner(row);
        if (genericCount(game, (ownerRow << 1) | 0) || genericCount(game, (row << 1) | 1))
        {
            replaceInstantiations(*c, ownerRow, row, work);
            continue;
        }
        Type* owner = typeFromDef(game, ownerRow, 0, 0);
        if (owner->kind != kClass && owner->kind != kValue)
            fail("a woven method belongs to a primitive type");
        markReplace(*c, methodFromDef(owner, row, 0, 0), work);
    }
    for (uint32_t i = 0; i < work.count; ++i)
    {
        Method* m = work[i];
        if (!m->known || !m->known->inlinedInto)
            continue;
        Vec<uint32_t>& callers = *m->known->inlinedInto;
        for (uint32_t k = 0; k < callers.count; ++k)
        {
            MapMethod* mm = w->map.methodList[callers[k]];
            markReplace(*c, methodFromKey(mm->key), work);
        }
    }
    out.replaced = work.count;
    const Target& target = *w->target;
    uint32_t entryStubs = c->out.code.count * 4;
    for (uint32_t i = 0; i < work.count * target.farJumpWords; ++i)
        c->out.code.push(target.emptyWord());
    uint64_t t1 = in.ticks();
    out.ticksSetup = t1 - t0;
    out.memorySetup = gArena->used;

    for (;;)
    {
        while ((sCompiling = c->nextMethod()))
        {
            if (!tryCompile(*c, sCompiling))
                skipMethod(*c, sCompiling);
            clearScratch();
            reportProgress(in, *c);
        }
        finishTypes(*c);
        if (c->queue.count == c->queued)
            break;
    }
    for (uint32_t i = 0; i < sHolders.count; ++i)
        emitHolder(*c, *sHolders[i]);
    patchGameIfaces(*c);

    sImage->setTextSize(c->out.code.count * 4);
    for (uint32_t i = 0; i < work.count; ++i)
    {
        Method* m = work[i];
        if (!m->known || !m->known->addr || !(m->known->flags & mmCode))
            continue;
        uint32_t from = m->known->addr;
        uint32_t to = sImage->place(c->out.textBase + m->codeOffset);
        if (!target.canJump(from, to) && target.farJumpWords)
        {
            uint32_t at = entryStubs + i * target.farJumpWords * 4;
            target.farJump(*c, at, 0, m);
            to = sImage->place(c->out.textBase + at);
        }
        if (!target.canJump(from, to))
            fail("woven method entry is out of branch range:", m->key);
        c->out.patches.push(Patch{from, target.patchJump(target.jumpWord(), (int32_t)(to - from)), 0, true, false});
    }

    while (c->out.data.count % 64)
        c->out.data.push(0);
    uint32_t lo = mapRuntime(w->map, "rt_extra_static_lo");
    uint32_t hi = mapRuntime(w->map, "rt_extra_static_hi");
    c->out.patches.push(Patch{lo, c->out.dataBase, 0, false, true});
    c->out.patches.push(Patch{hi, c->out.dataBase + c->out.data.count, 0, false, true});

    Vec<Link> textLinks;
    Vec<Link> dataLinks;
    linkCode(*c, textLinks);
    linkData(*c, dataLinks);
    Vec<ImagePatch> patches;
    for (uint32_t i = 0; i < c->out.patches.count; ++i)
    {
        const Patch& p = c->out.patches[i];
        uint32_t value = methodAddress(*c, p.method, p.value);
        if (p.pointer)
            value = sImage->place(value);
        patches.push(ImagePatch{p.addr, value, p.pointer});
        if (in.listing && !p.branch)
            in.listing(in.listingContext, p.pointer ? "patch pointer" : "patch word", p.addr, value, -1);
    }
    uint32_t textSize = c->out.code.count * 4;
    if (in.listing)
        for (uint32_t i = 0; i < c->queue.count; ++i)
        {
            Method* m = c->queue[i];
            uint32_t end = i + 1 < c->queue.count ? c->queue[i + 1]->codeOffset : textSize;
            Text label;
            label.add(fullName(m->owner));
            label.add("::");
            label.add(m->name);
            in.listing(in.listingContext, label.data, sImage->place(c->out.textBase + m->codeOffset), end - m->codeOffset,
                       modIndex(m->owner->asmb));
        }
    uint8_t* text = allocArray<uint8_t>(textSize + 4);
    for (uint32_t i = 0; i < c->out.code.count; ++i)
        target.putInt(text + i * 4, c->out.code[i]);
    uint64_t t2 = in.ticks();
    out.ticksCompile = t2 - t1;
    out.memoryCompile = gArena->used;
    trace(in, "compiled");

    ImageEdit e{};
    e.text = text;
    e.textSize = textSize;
    e.textLinks = textLinks.items;
    e.textLinkCount = textLinks.count;
    e.data = c->out.data.items;
    e.dataSize = c->out.data.count;
    e.dataLinks = dataLinks.items;
    e.dataLinkCount = dataLinks.count;
    e.patches = patches.items;
    e.patchCount = patches.count;
    if (!in.write)
        fail("no output writer");
    out.programSize = sImage->write(e, in.write, in.writeContext);
    out.ticksWrite = in.ticks() - t2;
    out.methods = c->methodsCompiled;
    out.ilBytes = c->ilBytes;
    out.codeBytes = textSize;
    out.dataBytes = c->out.data.count;
    out.patches = patches.count;
    return 1;
}

}

int c1Compile(const C1Input& in, C1Output& out)
{
    using namespace c1;
    out = C1Output();
    out.errorMod = -1;
    sOut = &out;
    static Arena arena;
    arena.base = (uint8_t*)in.memory;
    arena.size = in.memorySize;
    arena.used = 0;
    arena.scratch = 0;
    arena.peak = 0;
    gArena = &arena;
    resetInterned();
    sCompiling = 0;
    sCanSkipMethod = false;
    gWorld = 0;
    if (C1_JUMP_POINT(sJump))
    {
        Type* unfinished = unfinishedModType();
        if (in.diagnostics)
        {
            in.diagnostics->failed = sCompiling;
            in.diagnostics->failedType = unfinished;
        }
        if (unfinished && !sCompiling)
        {
            out.errorMod = modIndex(unfinished->asmb);
            Text what;
            what.add(out.error);
            what.add(" in");
            setError(what.data, fullName(unfinished));
        }
        uint32_t n = textLen(out.error);
        int depth = 0;
        for (Method* m = sCompiling; m && (depth < 8 || out.errorMod < 0); m = m->requestedBy, ++depth)
        {
            if (out.errorMod < 0 && m->asmb && m->asmb->isMod)
                out.errorMod = modIndex(m->asmb);
            if (depth >= 8)
                continue;
            Text label;
            label.add(m->owner ? fullName(m->owner) : "?");
            label.add("::");
            label.add(m->name ? m->name : "?");
            const char* k = label.intern();
            const char* sep = depth ? " <- " : " in ";
            for (const char* p = sep; *p && n < sizeof(out.error) - 1; ++p)
                out.error[n++] = *p;
            for (const char* p = k; *p && n < sizeof(out.error) - 1; ++p)
                out.error[n++] = *p;
        }
        out.error[n] = 0;
        out.ok = 0;
        out.peakMemory = arena.peak;
        return 0;
    }
    out.ok = run(in, out);
    out.peakMemory = arena.peak;
    return out.ok;
}
