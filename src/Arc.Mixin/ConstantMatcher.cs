using System;
using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal static class ConstantMatcher
{
    public static List<Instr> Find(Module game, MethodBody body, object constant)
    {
        List<Instr> found = new List<Instr>();
        for (int i = 0; i < body.Code.Count; ++i)
        {
            Instr instruction = body.Code[i];
            bool widened = i + 1 < body.Code.Count && TryReadInt(instruction, out _) && IsWidening(body.Code[i + 1]);
            if (Matches(game, instruction, constant, widened))
                found.Add(widened ? body.Code[i + 1] : instruction);
        }

        return found;
    }

    private static bool Matches(Module game, Instr instruction, object constant, bool widened)
    {
        switch (constant)
        {
            case int number:
                return !widened && TryReadInt(instruction, out int small) && small == number;
            case long number when widened:
                return TryReadInt(instruction, out int narrow) && narrow == number;
            case long number:
                return instruction.Code == OpCodes.LdcI8 && instruction.Value == number;
            case float number:
                return instruction.Code == OpCodes.LdcR4 &&
                       (int)instruction.Value == BitConverter.SingleToInt32Bits(number);
            case double number:
                return instruction.Code == OpCodes.LdcR8 && instruction.Value == BitConverter.DoubleToInt64Bits(number);
            case string text:
                return instruction.Code == OpCodes.Ldstr &&
                       game.Image.UserString(Token.Row(instruction.TokenValue)) == text;
            default:
                return false;
        }
    }

    private static bool IsWidening(Instr instruction)
    {
        return instruction.Code == OpCodes.ConvI8 || instruction.Code == OpCodes.ConvU8;
    }

    private static bool TryReadInt(Instr instruction, out int value)
    {
        ushort code = instruction.Code;
        if (code >= OpCodes.LdcI4M1 && code <= OpCodes.LdcI48)
        {
            value = code - OpCodes.LdcI40;
            return true;
        }

        value = (int)instruction.Value;
        return code == OpCodes.LdcI4S || code == OpCodes.LdcI4;
    }
}
