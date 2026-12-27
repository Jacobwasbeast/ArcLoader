#pragma once
#include "c1base.h"

namespace c1
{

enum Table
{
    tModule = 0x00, tTypeRef = 0x01, tTypeDef = 0x02, tFieldPtr = 0x03, tField = 0x04, tMethodPtr = 0x05, tMethodDef = 0x06,
    tParamPtr = 0x07, tParam = 0x08, tInterfaceImpl = 0x09, tMemberRef = 0x0A, tConstant = 0x0B, tCustomAttribute = 0x0C,
    tFieldMarshal = 0x0D, tDeclSecurity = 0x0E, tClassLayout = 0x0F, tFieldLayout = 0x10, tStandAloneSig = 0x11,
    tEventMap = 0x12, tEventPtr = 0x13, tEvent = 0x14, tPropertyMap = 0x15, tPropertyPtr = 0x16, tProperty = 0x17,
    tMethodSemantics = 0x18, tMethodImpl = 0x19, tModuleRef = 0x1A, tTypeSpec = 0x1B, tImplMap = 0x1C, tFieldRVA = 0x1D,
    tEncLog = 0x1E, tEncMap = 0x1F, tAssembly = 0x20, tAssemblyProcessor = 0x21, tAssemblyOS = 0x22, tAssemblyRef = 0x23,
    tAssemblyRefProcessor = 0x24, tAssemblyRefOS = 0x25, tFile = 0x26, tExportedType = 0x27, tManifestResource = 0x28,
    tNestedClass = 0x29, tGenericParam = 0x2A, tMethodSpec = 0x2B, tGenericParamConstraint = 0x2C, kTableCount = 0x2D
};

struct Blob
{
    const uint8_t* at;
    uint32_t size;
};

struct SigReader
{
    const uint8_t* at;
    const uint8_t* end;

    uint8_t byte();
    uint8_t peek() const { return at < end ? *at : 0; }
    uint32_t compressed();
    uint32_t typeDefOrRef();
};

struct EhClause
{
    uint32_t flags;
    uint32_t tryStart;
    uint32_t tryEnd;
    uint32_t handlerStart;
    uint32_t handlerEnd;
    uint32_t classToken;
    uint32_t filterStart;
};

struct MethodBody
{
    const uint8_t* il;
    uint32_t ilSize;
    uint32_t maxStack;
    uint32_t localSig;
    bool initLocals;
    bool hasEh;
    EhClause* clauses;
    uint32_t clauseCount;
};

struct Assembly
{
    const char* name;
    const char* id;
    bool isGame;
    bool isMod;
    bool isLibrary;
    const uint8_t* file;
    uint32_t fileSize;
    struct Section
    {
        uint32_t va, vsize, raw, rawSize;
    } sections[16];
    uint32_t sectionCount;

    const uint8_t* strings;
    uint32_t stringsSize;
    const uint8_t* blobs;
    uint32_t blobsSize;
    const uint8_t* userStrings;
    uint32_t userStringsSize;
    uint32_t rows[kTableCount];
    const uint8_t* tables[kTableCount];
    uint32_t rowSize[kTableCount];
    uint8_t colOffset[kTableCount][10];
    uint8_t colSize[kTableCount][10];
    bool wideStrings, wideGuids, wideBlobs;

    Map typeIndex;

    const uint8_t* rva(uint32_t rva) const;
    const uint8_t* row(int table, uint32_t index) const;
    uint32_t col(int table, uint32_t index, int column) const;
    const char* str(uint32_t offset) const;
    Blob blob(uint32_t offset) const;

    uint32_t typeFieldStart(uint32_t typeRow) const;
    uint32_t typeFieldEnd(uint32_t typeRow) const;
    uint32_t typeMethodStart(uint32_t typeRow) const;
    uint32_t typeMethodEnd(uint32_t typeRow) const;
    uint32_t enclosingType(uint32_t typeRow) const;
    uint32_t methodOwner(uint32_t methodRow) const;
    uint32_t fieldOwner(uint32_t fieldRow) const;
    uint32_t fieldRva(uint32_t fieldRow) const;
    uint32_t classSize(uint32_t typeRow) const;
    uint32_t classPacking(uint32_t typeRow) const;
    uint32_t fieldOffset(uint32_t fieldRow) const;
    MethodBody body(uint32_t methodRow) const;
    uint32_t findType(const char* ns, const char* name) const;
    uint32_t findNested(uint32_t outerRow, const char* name) const;
    const char* assemblyName() const;
};

void loadAssembly(Assembly& a, const char* name, const uint8_t* file, uint32_t size);

}
