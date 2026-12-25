#include "rt.h"
#include "rt2.h"
#include "gc.h"
#include "arc_helpers.h"

extern const RtType RTA_u1;
extern "C" double rt_floor(double x);
extern "C" float rt_floorf(float x);
extern "C" double rt_ceil(double x);
extern "C" double sqrt(double x);
extern "C" float sqrtf(float x);

extern "C"
{

void* arc_new(uint32_t size, const RtType* type)
{
    return rt_new(size, type);
}

void* arc_newarr(const RtType* type, int32_t count, uint32_t elemSize)
{
    if (count < 0)
        rt_throw("overflow");
    return rt_newarr(type, count, elemSize);
}

void* arc_castclass(void* obj, const RtType* to)
{
    return rt_castclass(obj, to);
}

void* arc_isinst(void* obj, const RtType* to)
{
    return rt_isinst(obj, to);
}

void* const* arc_iface(void* obj, const RtType* iface)
{
    return rt_iface(obj, iface);
}

void arc_throw(int32_t kind)
{
    static const char* const kTexts[] = {"null", "range", "invalid cast", "divide by zero", "overflow", "covariance"};
    rt_throw(kind >= 0 && kind < 6 ? kTexts[kind] : "overflow");
}

void arc_wb_range(void* p, uint32_t n)
{
    if (n)
        rt_wb_range(p, n);
}

void arc_wb_any(void* p)
{
    RT_WB_ANY(p);
}

void arc_covariant(void* arr, void* value)
{
    if (value != 0)
    {
        const RtType* e = rt_type_of(arr)->elem;
        if (rt_type_of(value) != e && !rt_assignable(rt_type_of(value), e))
            rt_throw("covariance");
    }
}

void arc_memcpy(void* dst, const void* src, uint32_t n)
{
    memmove(dst, src, n);
}

void arc_memzero(void* dst, uint32_t n)
{
    memset(dst, 0, n);
}

int32_t arc_div_i4(int32_t a, int32_t b) { return rt_div_i4(a, b); }
int32_t arc_rem_i4(int32_t a, int32_t b) { return rt_rem_i4(a, b); }
int32_t arc_div_u4(int32_t a, int32_t b) { return rt_div_u4(a, b); }
int32_t arc_rem_u4(int32_t a, int32_t b) { return rt_rem_u4(a, b); }
int64_t arc_div_i8(int64_t a, int64_t b) { return rt_div_i8(a, b); }
int64_t arc_rem_i8(int64_t a, int64_t b) { return rt_rem_i8(a, b); }
int64_t arc_div_u8(int64_t a, int64_t b) { return rt_div_u8(a, b); }
int64_t arc_rem_u8(int64_t a, int64_t b) { return rt_rem_u8(a, b); }
int64_t arc_mul_i8(int64_t a, int64_t b) { return (int64_t)((uint64_t)a * (uint64_t)b); }
int64_t arc_shl_i8(int64_t a, int32_t n) { return (int64_t)((uint64_t)a << (n & 63)); }
int64_t arc_shr_i8(int64_t a, int32_t n) { return a >> (n & 63); }
int64_t arc_shr_u8(int64_t a, int32_t n) { return (int64_t)((uint64_t)a >> (n & 63)); }
int32_t arc_d2i4(double d) { return rt_d2i4(d); }
uint32_t arc_d2u4(double d) { return rt_d2u4(d); }
int64_t arc_d2i8(double d) { return rt_d2i8(d); }
uint64_t arc_d2u8(double d) { return rt_d2u8(d); }
double arc_i8_to_r8(int64_t v) { return (double)v; }
double arc_u8_to_r8(uint64_t v) { return (double)v; }
double arc_fmod(double a, double b) { return rt_fmod(a, b); }
float arc_fmodf(float a, float b) { return rt_fmodf(a, b); }

void arc_ovf()
{
    rt_throw("overflow");
}

int64_t arc_add_ovf_i8(int64_t a, int64_t b)
{
    int64_t result;
    if (__builtin_add_overflow(a, b, &result))
        rt_throw("overflow");
    return result;
}

uint64_t arc_add_ovf_u8(uint64_t a, uint64_t b)
{
    uint64_t result;
    if (__builtin_add_overflow(a, b, &result))
        rt_throw("overflow");
    return result;
}

int64_t arc_sub_ovf_i8(int64_t a, int64_t b)
{
    int64_t result;
    if (__builtin_sub_overflow(a, b, &result))
        rt_throw("overflow");
    return result;
}

uint64_t arc_sub_ovf_u8(uint64_t a, uint64_t b)
{
    uint64_t result;
    if (__builtin_sub_overflow(a, b, &result))
        rt_throw("overflow");
    return result;
}

int64_t arc_mul_ovf_i8(int64_t a, int64_t b)
{
    int64_t result;
    if (__builtin_mul_overflow(a, b, &result))
        rt_throw("overflow");
    return result;
}

uint64_t arc_mul_ovf_u8(uint64_t a, uint64_t b)
{
    uint64_t result;
    if (__builtin_mul_overflow(a, b, &result))
        rt_throw("overflow");
    return result;
}

int64_t arc_d2i8_ovf(double d)
{
    if (!(d >= -9223372036854775808.0 && d < 9223372036854775808.0))
        rt_throw("overflow");
    return rt_d2i8(d);
}

uint64_t arc_d2u8_ovf(double d)
{
    if (!(d > -1.0 && d < 18446744073709551616.0))
        rt_throw("overflow");
    return rt_d2u8(d);
}

void* arc_md_new(const RtType* type, uint32_t elem, int32_t rank, const int32_t* dims)
{
    switch (rank)
    {
        case 2: return rt_md_new(type, elem, 2, dims[0], dims[1]);
        case 3: return rt_md_new(type, elem, 3, dims[0], dims[1], dims[2]);
        case 4: return rt_md_new(type, elem, 4, dims[0], dims[1], dims[2], dims[3]);
        default: rt_throw("overflow");
    }
    return 0;
}

void* arc_md_addr(void* arr, uint32_t elem, int32_t rank, const int32_t* index)
{
    switch (rank)
    {
        case 2: return rt_md_addr(arr, elem, 2, index[0], index[1]);
        case 3: return rt_md_addr(arr, elem, 3, index[0], index[1], index[2]);
        case 4: return rt_md_addr(arr, elem, 4, index[0], index[1], index[2], index[3]);
        default: rt_throw("range");
    }
    return 0;
}

void arc_array_copy5(void* src, int32_t srcIndex, void* dst, int32_t dstIndex, int32_t count)
{
    rt_array_copy5(src, srcIndex, dst, dstIndex, count);
}

void arc_array_clear(void* arr, int32_t start, int32_t count)
{
    rt_array_clear(arr, start, count);
}

int32_t arc_obj_hash(void* obj)
{
    return obj ? rt_obj_hash(obj) : 0;
}

void* arc_type_for(RtNative handle)
{
    return k_type_for(handle);
}

void arc_stub_fail(const char* what)
{
    rt_stub_fail(what);
}

void* arc_localloc(uint32_t size)
{
    if ((int32_t)size < 0)
        rt_throw("overflow");
    return RT_ARR_DATA(rt_newarr(&RTA_u1, (int32_t)size, 1));
}

extern void* const arc_helpers[];
#define ARC_HELPER_ENTRY(name) (void*)name,
__attribute__((used)) void* const arc_helpers[] = {ARC_HELPERS(ARC_HELPER_ENTRY)};
#undef ARC_HELPER_ENTRY

}
