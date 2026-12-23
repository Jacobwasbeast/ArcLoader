namespace Arc.Metadata;

public sealed class EhClause
{
    public uint Flags { get; set; }
    public Instr TryStart { get; set; }
    public Instr TryEnd { get; set; }
    public Instr HandlerStart { get; set; }
    public Instr HandlerEnd { get; set; }
    public uint ClassToken { get; set; }
    public Instr FilterStart { get; set; }
}
