#pragma once

#define ARC_HELPERS(X) \
    X(arc_new) X(arc_newarr) X(arc_castclass) X(arc_isinst) X(arc_iface) X(arc_throw) X(arc_wb_range) X(arc_wb_any) \
    X(arc_covariant) X(arc_memcpy) X(arc_memzero) X(arc_div_i4) X(arc_rem_i4) X(arc_div_u4) X(arc_rem_u4) X(arc_div_i8) \
    X(arc_rem_i8) X(arc_div_u8) X(arc_rem_u8) X(arc_mul_i8) X(arc_shl_i8) X(arc_shr_i8) X(arc_shr_u8) X(arc_d2i4) \
    X(arc_d2u4) X(arc_d2i8) X(arc_d2u8) X(arc_i8_to_r8) X(arc_u8_to_r8) X(arc_fmod) X(arc_fmodf) X(arc_ovf) X(arc_md_new) \
    X(arc_add_ovf_i8) X(arc_add_ovf_u8) X(arc_sub_ovf_i8) X(arc_sub_ovf_u8) X(arc_mul_ovf_i8) X(arc_mul_ovf_u8) X(arc_d2i8_ovf) X(arc_d2u8_ovf) \
    X(arc_md_addr) X(arc_array_copy5) X(arc_array_clear) X(arc_obj_hash) X(arc_type_for) X(arc_stub_fail) X(arc_localloc) \
    X(rt_box) X(rt_unbox_check) X(rt_throw_obj) X(rt_rethrow) X(rt_exception_current) X(rt_cctor_run) X(rt_gc_poll) \
    X(rt_singleton) X(rt_atomic_add32) X(rt_atomic_add64) X(rt_atomic_and32) X(rt_atomic_and64) X(rt_atomic_cas32) \
    X(rt_atomic_cas8) X(rt_atomic_cas16) X(rt_atomic_xchg8) X(rt_atomic_xchg16) \
    X(rt_atomic_cas64) X(rt_atomic_casp) X(rt_atomic_dec32) X(rt_atomic_dec64) X(rt_atomic_inc32) X(rt_atomic_inc64) \
    X(rt_atomic_or32) X(rt_atomic_or64) X(rt_atomic_read64) X(rt_atomic_xchg32) X(rt_atomic_xchg64) X(rt_atomic_xchgp) \
    X(gc_enter_native) X(gc_leave_native) X(rt_md_data) X(k_type_is_value) X(sqrt) X(sqrtf) X(rt_floor) X(rt_floorf) \
    X(rt_ceil)
