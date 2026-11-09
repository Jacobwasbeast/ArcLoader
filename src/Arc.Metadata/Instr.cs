namespace Arc.Metadata;

public sealed class Instr
{
    public ushort Code;
    public long Value;
    public double Real;
    public Instr Target;
    public Instr[] Targets;
    public long[] SwitchRaw;
    public int Offset;

    public static Instr Op(ushort code)
    {
        return new Instr { Code = code };
    }

    public static Instr Tok(ushort code, uint token)
    {
        return new Instr { Code = code, Value = token };
    }

    public static Instr Int(ushort code, long value)
    {
        return new Instr { Code = code, Value = value };
    }

    public static Instr Jump(ushort code, Instr target)
    {
        return new Instr { Code = code, Target = target };
    }

    public uint TokenValue => (uint)Value;

    public override string ToString()
    {
        return Code.ToString("x") + " " + Value;
    }
}
