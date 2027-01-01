#pragma once
#include "c1image.h"
#include "c1world.h"

namespace c1
{

struct Fix
{
    uint32_t at;
    LinkKind kind;
    uint32_t addr;
    Method* method;
};

struct Patch
{
    uint32_t addr;
    uint32_t value;
    Method* method;
    bool branch;
    bool pointer;
};

struct Out
{
    Vec<uint32_t> code;
    Vec<Fix> codeFix;
    Vec<uint8_t> data;
    Vec<Fix> dataFix;
    Vec<Patch> patches;
    uint32_t textBase;
    uint32_t dataBase;
};

struct Runtime
{
    uint32_t newObj;
    uint32_t newArr;
    uint32_t castClass;
    uint32_t isInst;
    uint32_t iface;
    uint32_t box;
    uint32_t unbox;
    uint32_t throwKind;
    uint32_t throwObj;
    uint32_t rethrow;
    uint32_t cctorRun;
    uint32_t gcPoll;
    uint32_t gcFlag;
    uint32_t gcEnter;
    uint32_t gcLeave;
    uint32_t cardTable;
    uint32_t wbRange;
    uint32_t wbAny;
    uint32_t covariant;
    uint32_t memCopy;
    uint32_t memZero;
    uint32_t divI4;
    uint32_t remI4;
    uint32_t divU4;
    uint32_t remU4;
    uint32_t divI8;
    uint32_t remI8;
    uint32_t divU8;
    uint32_t remU8;
    uint32_t mulI8;
    uint32_t shlI8;
    uint32_t shrI8;
    uint32_t shrU8;
    uint32_t d2i4;
    uint32_t d2u4;
    uint32_t d2i8;
    uint32_t d2u8;
    uint32_t i8ToR8;
    uint32_t u8ToR8;
    uint32_t fmod;
    uint32_t fmodf;
    uint32_t ovf;
    uint32_t addOvfI8;
    uint32_t addOvfU8;
    uint32_t subOvfI8;
    uint32_t subOvfU8;
    uint32_t mulOvfI8;
    uint32_t mulOvfU8;
    uint32_t d2i8Ovf;
    uint32_t d2u8Ovf;
    uint32_t mdNew;
    uint32_t mdAddr;
    uint32_t arrayCopy;
    uint32_t arrayClear;
    uint32_t typeFor;
    uint32_t objHash;
    uint32_t stubFail;
    uint32_t localloc;
    uint32_t tryTop;
    uint32_t curEx;
    uint32_t tls;
    uint32_t tlsRaw;
    uint32_t delegateTarget;
    uint32_t delegateFn;
    uint32_t delegateList;
    uint32_t delegateSize;
    uint32_t stringLength;
    uint32_t stringChars;
    uint32_t rtString;
    uint32_t rtArray;
    uint32_t vtArray;
    uint32_t rtObject;
};

struct Diagnostics
{
    uint32_t instruction = 0;
    Method* failed = nullptr;
    Type* failedType = nullptr;
    virtual void reference(Method* caller, Method* callee) = 0;
    virtual void unavailable(Method* method) = 0;
    virtual void skipped(Method* method, const char* reason) = 0;
};

struct Compiler
{
    Diagnostics* diagnostics;
    World* w;
    Out out;
    Runtime rt;
    Vec<Method*> queue;
    Vec<Vec<Method*>> waiting;
    uint32_t queued;
    Map strings;
    Map ownedRt;
    Vec<Type*> ownedTypes;
    Vec<Type*> instantiated;
    Vec<Method*> slotCalls;
    Map slotWanted;
    Map ifaceWanted;
    Vec<Method*> ifaceCalls;
    Vec<Type*> usedIfaces;
    uint32_t threadSlots;
    uint32_t threadBytes;
    uint32_t staticsStart;
    uint32_t methodsCompiled;
    uint32_t ilBytes;

    void enqueue(Method* m);
    Method* nextMethod();
    uint32_t dataAlloc(uint32_t size, uint32_t align);
    void dataWord(uint32_t offset, uint32_t value);
    void dataAddr(uint32_t offset, uint32_t addr, Method* method);
    uint32_t dataText(const char* s);
    uint32_t stringLiteral(const uint16_t* chars, uint32_t n);
    uint32_t doubleConst(uint64_t bits);
    uint32_t rtOf(Type* t);
    uint32_t newThreadStatic(Field* f);
    uint32_t staticAddr(Field* f);
    bool cctorOf(Type* t, uint32_t* state, Method** fn);
    uint32_t precompiled(Method* m);
    void instantiate(Type* t);
    void wantSlot(Type* owner, int slot);
    void wantIface(Type* iface, uint32_t slot);
};

uint32_t runtimeSymbol(const char* name);
void compileMethod(Compiler& c, Method* m);
void compileUnavailable(Compiler& c, Method* m);
void initRuntime(Compiler& c);
void finishTypes(Compiler& c);

}
