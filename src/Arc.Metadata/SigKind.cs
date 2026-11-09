namespace Arc.Metadata;

public enum SigKind : byte
{
    Prim, Class, ValueType, SzArray, Array, ByRef, Ptr, GenericInst, Var, MVar, FnPtr, Pinned, Sentinel,
}
