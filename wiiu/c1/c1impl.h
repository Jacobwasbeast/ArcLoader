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
    bool cond;
};

enum Cond : uint8_t { cEq, cNe, cLt, cGe, cGt, cLe, cLtU, cGeU, cGtU, cLeU, cFLt, cFGt, cFEq, cFUn, cFNotLt, cFNotGt, cFNotEq, cFNotUn };

struct G
{
    Compiler* c;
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

static inline uint32_t d16(int32_t v) { return (uint32_t)v & 0xFFFF; }
static inline uint32_t iD(uint32_t op, uint32_t rt, uint32_t ra, int32_t d) { return (op << 26) | (rt << 21) | (ra << 16) | d16(d); }
static inline uint32_t iX(uint32_t rt, uint32_t ra, uint32_t rb, uint32_t xo, uint32_t rc = 0) { return (31u << 26) | (rt << 21) | (ra << 16) | (rb << 11) | (xo << 1) | rc; }
static inline uint32_t iF(uint32_t op, uint32_t frt, uint32_t fra, uint32_t frb, uint32_t frc, uint32_t xo) { return (op << 26) | (frt << 21) | (fra << 16) | (frb << 11) | (frc << 6) | (xo << 1); }
static inline uint32_t iRlwinm(uint32_t ra, uint32_t rs, uint32_t sh, uint32_t mb, uint32_t me) { return (21u << 26) | (rs << 21) | (ra << 16) | (sh << 11) | (mb << 6) | (me << 1); }

enum PpcOp
{
    opAddi = 14, opAddis = 15, opLwz = 32, opLbz = 34, opLhz = 40, opLha = 42, opStw = 36, opStwu = 37, opStb = 38, opSth = 44,
    opLfs = 48, opLfd = 50, opStfs = 52, opStfd = 54, opOri = 24, opOris = 25, opXoris = 27, opAndi = 28, opMulli = 7,
    opSubfic = 8, opCmpli = 10, opCmpi = 11, opLmw = 46, opStmw = 47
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
void li32(G& g, uint32_t reg, int32_t value);
void lwz(G& g, uint32_t rt, int32_t off, uint32_t ra = 1);
void stw(G& g, uint32_t rs, int32_t off, uint32_t ra = 1);
void addi(G& g, uint32_t rt, uint32_t ra, int32_t v);
void mr(G& g, uint32_t ra, uint32_t rs);
void copyMem(G& g, uint32_t dstReg, int32_t dstOff, uint32_t srcReg, int32_t srcOff, uint32_t size);
void zeroMem(G& g, uint32_t dstReg, int32_t dstOff, uint32_t size);
void throwIf(G& g, Cond cond, int32_t kind);
void nullCheck(G& g, uint32_t reg);
void cardMark(G& g, uint32_t addrReg);
void gcPoll(G& g);
uint32_t temp(G& g, uint32_t size);

SType stOf(Type* t);
uint32_t stSize(const SType& s);
uint32_t slotAt(G& g, uint32_t depth);
void push(G& g, SType s);
SType pop(G& g);
SType topAt(G& g, uint32_t fromTop);

void loadValue(G& g, const SType& s, uint32_t off, uint32_t baseReg, uint32_t r0, uint32_t r1Reg, uint32_t f);
void storeValue(G& g, const SType& s, uint32_t off, uint32_t baseReg, uint32_t r0, uint32_t r1Reg, uint32_t f);
void loadTyped(G& g, Type* t, uint32_t baseReg, int32_t off, uint32_t dstDepth);
void storeTyped(G& g, Type* t, uint32_t baseReg, int32_t off, uint32_t srcDepth, bool barrier);
void narrowReg(G& g, Type* t, uint32_t reg);

void emitCall(G& g, Method* target, bool isNew, bool isVirt);
void emitDelegateInvoke(G& g);
bool emitIntrinsic(G& g, Method* target, bool isNew);
uint32_t methodCallAddr(Compiler& c, Method* m, bool* viaC1);

}
