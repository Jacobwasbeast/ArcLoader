namespace Arc.Metadata;

public sealed class EhClause
{
    public uint Flags;
    public Instr TryStart;
    public Instr TryEnd;
    public Instr HandlerStart;
    public Instr HandlerEnd;
    public uint ClassToken;
    public Instr FilterStart;
}
