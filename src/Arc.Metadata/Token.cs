namespace Arc.Metadata;

public static class Token
{
    public static uint Make(TableId table, uint row)
    {
        return ((uint)table << 24) | row;
    }

    public static TableId Table(uint token)
    {
        return (TableId)(token >> 24);
    }

    public static uint Row(uint token)
    {
        return token & 0xFFFFFF;
    }

    public static bool IsNil(uint token)
    {
        return (token & 0xFFFFFF) == 0;
    }
}
