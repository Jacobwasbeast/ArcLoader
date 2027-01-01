#pragma once
#include "c1map.h"
#include "c1meta.h"

namespace c1
{

enum TKind : uint8_t { kPrim, kClass, kValue, kArray, kMdArray, kByRef, kVar, kMVar };
enum Prim : uint8_t { pVoid, pBool, pChar, pI1, pU1, pI2, pU2, pI4, pU4, pI8, pU8, pR4, pR8, pI, pU, pNone };

struct Method;
struct Field;
struct Type;
struct Target;

struct SlotInfo
{
    const char* key;
    Method* decl;
    Type* declarer;
    bool isAbstract;
};

struct Type
{
    TKind kind;
    Prim prim;
    const char* key;
    Assembly* asmb;
    uint32_t row;
    Type** args;
    uint32_t argCount;
    Type* elem;
    uint32_t rank;
    uint32_t varIndex;

    const char* name;
    const char* ns;
    const char* fullName;
    bool isInterface;
    bool isAbstract;
    bool isDelegate;
    bool hasCctor;
    bool isObject;
    bool isString;

    bool baseDone;
    Type* base;
    bool fieldsDone;
    Vec<Field*> fields;
    bool layoutDone;
    uint32_t size;
    uint32_t align;
    bool slotsDone;
    Vec<SlotInfo> slots;
    bool ifacesDone;
    Vec<Type*> ifaces;
    uint8_t* variance;

    const MapType* known;
    bool instantiated;
    uint32_t rtAddr;
    int32_t rtData;
    uint32_t vtAddr;
    int32_t vtData;
    uint32_t vtLen;
    bool emitted;

    bool cctorDone;
    uint32_t cctorState;
    Method* cctor;
    uint32_t singleton;
};

struct Field
{
    Type* owner;
    const char* name;
    uint32_t token;
    uint32_t flags;
    Type* type;
    bool isStatic;
    bool isThreadStatic;
    uint32_t inlineLength;
    uint32_t offset;
    bool placed;
    uint32_t staticAddr;
    bool threadRaw;
    uint32_t threadIndex;
    uint32_t rva;
    uint32_t blobAddr;
    uint32_t blobElement;
};

struct Method
{
    Type* owner;
    Assembly* asmb;
    uint32_t row;
    Type** margs;
    uint32_t margCount;
    const char* name;
    const char* key;
    uint32_t flags;
    uint32_t implFlags;
    bool isStatic;
    bool isVirtual;
    bool isAbstract;
    bool hasThis;
    Type* ret;
    Type** params;
    uint32_t paramCount;
    uint32_t genericParams;

    const MapMethod* known;
    uint32_t nativeAddr;
    const char* rtNative;
    bool replace;
    int32_t compileIndex;
    uint32_t codeOffset;
    Method* requestedBy;
    int32_t builtFor;
};

struct GenCtx
{
    Type** targs;
    uint32_t targCount;
    Type** margs;
    uint32_t margCount;
};

struct World
{
    ArcMap map;
    Assembly* game;
    Assembly* core;
    Vec<Assembly*> framework;
    Vec<Assembly*> mods;
    Map index;
    Map typeByKey;
    Map methodByKey;
    Type* prims[pNone];
    Type* object;
    Type* string;
    Type* valueType;
    Type* array;
    const Target* target;
    struct UnfinishedType* unfinished;
};

extern World* gWorld;

struct UnfinishedType
{
    Type* type;
    UnfinishedType* outer;

    explicit UnfinishedType(Type* t) : type(t), outer(gWorld->unfinished) { gWorld->unfinished = this; }
    ~UnfinishedType() { gWorld->unfinished = outer; }
};

Type* primType(Prim p);
Type* typeFromDef(Assembly* a, uint32_t row, Type** args, uint32_t argCount);
Type* typeFromToken(Assembly* a, uint32_t token, const GenCtx* ctx);
Type* typeFromRef(Assembly* a, uint32_t row);
Type* typeFromSig(SigReader& r, Assembly* a, const GenCtx* ctx);
Type* findCore(const char* ns, const char* name);
Type* findGeneric(const char* ns, const char* name, Type** args, uint32_t argCount);
Type* arrayOf(Type* elem);
Type* mdArrayOf(Type* elem, uint32_t rank);
Type* byRefOf(Type* inner);
Type* baseOf(Type* t);
Type* enumUnderlying(Assembly* a, uint32_t row);
bool isValueType(Type* t);
bool isRef(Type* t);
bool derivesFrom(Type* t, Type* base);
bool containsRefs(Type* t);
void requireFields(Type* t);
void requireLayout(Type* t);
uint32_t valueSize(Type* t);
uint32_t valueAlign(Type* t);
uint32_t primSize(Prim p);
Type* holderOf(Prim p);
Prim primOfHolder(Type* t);
Vec<SlotInfo>& slotsOf(Type* t);
Vec<Type*>& interfacesOf(Type* t);
bool isVariantIface(Type* iface);
Type* ifaceSource(Type* t, Type* iface);
int slotOf(Type* t, Method* m);
uint32_t interfaceSlot(Method* m);
Method* findInterfaceImpl(Type* t, Method* decl);
Method* findVirtualImpl(Type* t, Method* decl);
const char* fullName(Type* t);
const char* sigKeyOf(Method* m);

Method* methodFromDef(Type* owner, uint32_t row, Type** margs, uint32_t margCount);
Method* methodFromToken(Assembly* a, uint32_t token, const GenCtx* ctx);
Field* fieldFromToken(Assembly* a, uint32_t token, const GenCtx* ctx);
Field* fieldOf(Type* t, uint32_t token);
Method* findMethodByName(Type* t, const char* name, uint32_t paramCount);
Method* stringCtor(Method* ctor);
GenCtx ctxOf(Method* m);
bool isDelegateType(Type* t);

void initWorld(World& w);

}
