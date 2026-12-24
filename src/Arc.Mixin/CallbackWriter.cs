using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class CallbackWriter
{
    private readonly Module _game;
    private readonly Importer _import;
    private readonly Dictionary<MethodContext, int> _locals = new Dictionary<MethodContext, int>();
    private uint _callbackType;
    private uint _getCancelled;
    private uint _refusalCtor;

    public CallbackWriter(Module game, Importer import)
    {
        _game = game;
        _import = import;
    }

    public void Call(MethodContext c, Injection hook, List<Instr> code)
    {
        int callback = Local(c);
        code.Add(Instr.Int(OpCodes.Ldloca, callback));
        code.Add(Instr.Tok(OpCodes.Initobj, _callbackType));
        MethodSig handler = hook.Signature;
        int tail = c.Sig.Return.IsVoid ? 1 : 2;
        c.LoadArgs(code, handler, 0, handler.Params.Length - tail);
        code.Add(Instr.Int(OpCodes.Ldloca, callback));
        if (!c.Sig.Return.IsVoid)
            code.Add(Instr.Int(OpCodes.Ldloca, c.ResultLocal));
        c.LoadLocals(code, hook);
        code.Add(Instr.Tok(OpCodes.Call, _import.ImportMethod(hook.Mod.Module, hook.Handler)));
        c.NeedStack(c.ArgCount + 2 + hook.LocalCount);
    }

    public void LeaveWhenCancelled(MethodContext c, List<Instr> code)
    {
        Instr resume = Instr.Op(OpCodes.Nop);
        TestCancelled(c, code, resume);
        code.Add(Instr.Jump(OpCodes.Leave, c.ExitTarget()));
        code.Add(resume);
    }

    public void ThrowWhenCancelled(MethodContext c, Injection hook, List<Instr> code)
    {
        if (_refusalCtor == 0)
        {
            uint exception = _import.ExternalType("System.Runtime", "System.InvalidOperationException");
            _refusalCtor = _import.MemberRef(exception, ".ctor", new byte[] { 0x20, 0x01, 0x01, 0x0E });
        }

        Instr resume = Instr.Op(OpCodes.Nop);
        TestCancelled(c, code, resume);
        code.Add(Instr.Tok(OpCodes.Ldstr, _game.Image.AddUserString(hook.Where +
            " cancelled inside a finally or filter block, where the method cannot return")));
        code.Add(Instr.Tok(OpCodes.Newobj, _refusalCtor));
        code.Add(Instr.Op(OpCodes.Throw));
        code.Add(resume);
    }

    private void TestCancelled(MethodContext c, List<Instr> code, Instr resume)
    {
        code.Add(Instr.Int(OpCodes.Ldloca, Local(c)));
        code.Add(Instr.Tok(OpCodes.Call, _getCancelled));
        code.Add(Instr.Jump(OpCodes.Brfalse, resume));
    }

    private int Local(MethodContext c)
    {
        if (_callbackType == 0)
        {
            _callbackType = _import.ExternalType("Arc.Runtime", "Arc.CallbackInfo");
            byte[] getter = { 0x20, 0x00, 0x02 };
            string name = "get_" + nameof(CallbackInfo.Cancelled);
            _getCancelled = Token.Table(_callbackType) == TableId.TypeDef
                ? _import.LocalMethod(_callbackType, name, getter)
                : _import.MemberRef(_callbackType, name, getter);
        }

        if (!_locals.TryGetValue(c, out int local))
        {
            local = c.AddLocal(new SigType { Kind = SigKind.ValueType, Token = _callbackType });
            _locals.Add(c, local);
        }

        return local;
    }
}
