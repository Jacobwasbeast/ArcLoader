#pragma once
#include "c1gen.h"

namespace c1
{

enum SK : uint8_t { skI4, skI8, skR4, skR8, skRef, skPtr, skVal };

struct SType
{
    SK k;
    Type* t;
    Field* field;
};

struct State
{
    bool known;
    uint32_t depth;
    SType* items;
};

struct TryRegion
{
    uint32_t start;
    uint32_t end;
    uint32_t clauseFirst;
    uint32_t clauseCount;
    uint32_t frame;
    uint32_t exSlot;
    int32_t recvLabel;
};

struct FinallyInfo
{
    uint32_t clause;
    uint32_t stateSlot;
    ScratchVec<uint32_t> ids;
    ScratchVec<int32_t> labels;
};

struct LabelFix
{
    uint32_t at;
    int32_t label;
};

enum Cond : uint8_t { cEq, cNe, cLt, cGe, cGt, cLe, cLtU, cGeU, cGtU, cLeU, cFLt, cFGt, cFEq, cFNotLt, cFNotGt, cFNotEq, cFLtOrUn, cFGtOrUn, cFGe, cFLe };

struct Target;

struct G
{
    Compiler* c;
    const Target* t;
    Method* m;
    Assembly* a;
    GenCtx ctx;
    MethodBody body;
    bool emit;

    ScratchVec<uint32_t> words;
    ScratchVec<Fix> fixes;
    ScratchVec<int32_t> labelPos;
    ScratchVec<LabelFix> labelFixes;
    int32_t* ilLabel;
    State* states;

    ScratchVec<SType> stack;
    bool dead;

    Type** argTypes;
    uint32_t argCount;
    uint32_t* argOff;
    Type** localTypes;
    uint32_t localCount;
    uint32_t* localOff;
    uint32_t slotSize[256];
    uint32_t slotOff[256];
    uint32_t maxDepth;
    uint32_t outArea;
    uint32_t frameSize;
    uint32_t nvBase;
    uint32_t tempBase;
    uint32_t tempUsed;
    uint32_t tempMax;
    uint32_t scratch;
    uint32_t retPtrSlot;
    uint32_t stackBase;
    bool hasEh;
    bool hiddenRet;
    Type* retType;
    int32_t epilogue;

    ScratchVec<TryRegion> trys;
    ScratchVec<FinallyInfo> finallys;
    uint32_t nextFinId;
    Type* constrained;
    bool isVolatile;
    uint8_t* endianSwap;
};

void put(G& g, uint32_t word);
int32_t newLabel(G& g);
void placeLabel(G& g, int32_t label);
void branch(G& g, int32_t label);
void branchIf(G& g, Cond cond, int32_t label);
void callAbs(G& g, uint32_t addr);
void callMethod(G& g, Method* m);
void loadAddr(G& g, uint32_t reg, uint32_t addr);
void loadAddrOf(G& g, uint32_t reg, Method* m);
void copyMem(G& g, uint32_t dstReg, int32_t dstOff, uint32_t srcReg, int32_t srcOff, uint32_t size);
void zeroMem(G& g, uint32_t dstReg, int32_t dstOff, uint32_t size);
void throwIf(G& g, Cond cond, int32_t kind);
void nullCheck(G& g, uint32_t reg);
void gcPoll(G& g);
uint32_t temp(G& g, uint32_t size);

SType stOf(Type* t);
SType nativeSt(Prim p);
uint32_t stSize(const SType& s);
uint32_t slotAt(G& g, uint32_t depth);
void loadSlotPointer(G& g, uint32_t reg, uint32_t depth);
void storeSlotPointer(G& g, uint32_t reg, uint32_t depth);
void loadSlotInt(G& g, uint32_t reg, uint32_t depth);
void storeSlotInt(G& g, uint32_t reg, uint32_t depth);
void loadSlotLow(G& g, uint32_t reg, uint32_t depth, SK kind);
void push(G& g, SType s);
SType pop(G& g);
SType topAt(G& g, uint32_t fromTop);

void loadTyped(G& g, Type* t, uint32_t baseReg, int32_t off, uint32_t dstDepth);
void storeTyped(G& g, Type* t, uint32_t baseReg, int32_t off, uint32_t srcDepth, bool barrier);
void narrowReg(G& g, Type* t, uint32_t reg);

void emitCall(G& g, Method* target, bool isNew, bool isVirt);
void emitDelegateInvoke(G& g);
bool emitIntrinsic(G& g, Method* target, bool isNew);
uint32_t methodCallAddr(Compiler& c, Method* m, bool* viaC1);

}
