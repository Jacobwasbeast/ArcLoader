using System.Collections.Generic;
using System.Text;
using Arc.Metadata;

namespace Arc.Mixin;

public sealed class Weaver
{
    private readonly Module mGame;
    private readonly Importer mImport;
    private readonly List<ModSource> mMods = new List<ModSource>();
    private readonly List<Injection> mInjections = new List<Injection>();
    private readonly List<string> mErrors = new List<string>();
    private uint mCallbackType;
    private uint mCancelledField;
    private List<BootEntry> mBoot;
    private string mBootGameDir;
    private string mBootConfigDir;
    private System.Func<Injection, bool> mClaims;

    public Weaver(Image game)
    {
        mGame = new Module(game);
        mImport = new Importer(mGame);
    }

    public Module Game => mGame;

    public void Bootstrap(List<BootEntry> entries, string gameDir = null, string configDir = null)
    {
        mBoot = entries;
        mBootGameDir = gameDir;
        mBootConfigDir = configDir;
    }

    public void AliasGame(string assembly)
    {
        mImport.Alias(assembly);
    }

    public void AddMod(string id, Image image)
    {
        ModSource mod = new ModSource { Id = id, Module = new Module(image), Order = mMods.Count };
        mMods.Add(mod);
        Collect(mod);
    }

    public void ClaimOnly(System.Func<Injection, bool> claims)
    {
        mClaims = claims;
    }

    private static string CleanTypeName(string name)
    {
        int comma = name.IndexOf(',');
        if (comma >= 0)
            name = name.Substring(0, comma);
        return name.Trim().Replace('+', '/');
    }

    private static string AssemblyOfTypeName(string name)
    {
        int comma = name.IndexOf(',');
        if (comma < 0)
            return null;
        int end = name.IndexOf(',', comma + 1);
        string assembly = (end < 0 ? name.Substring(comma + 1) : name.Substring(comma + 1, end - comma - 1)).Trim();
        return assembly.Length == 0 ? null : assembly;
    }

    private void Collect(ModSource mod)
    {
        Module m = mod.Module;
        for (int i = 0; i < m.Types.Count; ++i)
        {
            TypeInfo type = m.Types[i];
            List<CustomAttr> attrs = m.AttributesOf(type.Token);
            string target = null;
            string targetAssembly = null;
            int priority = 1000;
            List<string> whenUsed = null;
            for (int a = 0; a < attrs.Count; ++a)
            {
                string attrName = m.AttributeTypeName(attrs[a]);
                if (attrName == "Arc.WhenUsedAttribute")
                {
                    whenUsed ??= new List<string>();
                    whenUsed.Add((string)AttributeArgs.Read(m, attrs[a]).Fixed[0]);
                    continue;
                }
                if (attrName != "Arc.MixinAttribute")
                    continue;
                AttributeArgs args = AttributeArgs.Read(m, attrs[a]);
                string written = (string)args.Fixed[0];
                target = CleanTypeName(written);
                targetAssembly = AssemblyOfTypeName(written);
                if (args.Named.TryGetValue("Priority", out object p))
                    priority = (int)p;
            }
            if (target == null)
                continue;
            if ((type.Flags & 7) != 1 && (type.Flags & 7) != 2)
            {
                mErrors.Add(mod.Id + ": mixin class " + type.FullName + " must be public");
                continue;
            }
            for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            {
                List<CustomAttr> mattrs = m.AttributesOf(Token.Make(TableId.MethodDef, row));
                for (int a = 0; a < mattrs.Count; ++a)
                {
                    string name = m.AttributeTypeName(mattrs[a]);
                    Injection inj = null;
                    if (name == "Arc.InjectAttribute")
                    {
                        AttributeArgs args = AttributeArgs.Read(m, mattrs[a]);
                        inj = new Injection { Kind = InjectionKind.Inject, Method = (string)args.Fixed[0], At = (At)(int)args.Fixed[1] };
                        if (args.Named.TryGetValue("Target", out object t))
                            inj.Target = (string)t;
                        inj.Ordinal = args.Named.TryGetValue("Ordinal", out object o) ? (int)o : -1;
                        inj.After = args.Named.TryGetValue("After", out object af) && (bool)af;
                    }
                    else if (name == "Arc.RedirectAttribute")
                    {
                        AttributeArgs args = AttributeArgs.Read(m, mattrs[a]);
                        inj = new Injection { Kind = InjectionKind.Redirect, Method = (string)args.Fixed[0], Target = (string)args.Fixed[1] };
                        inj.Ordinal = args.Named.TryGetValue("Ordinal", out object o) ? (int)o : -1;
                    }
                    else if (name == "Arc.OverwriteAttribute")
                    {
                        AttributeArgs args = AttributeArgs.Read(m, mattrs[a]);
                        inj = new Injection { Kind = InjectionKind.Overwrite, Method = (string)args.Fixed[0] };
                    }
                    if (inj == null)
                        continue;
                    inj.Mod = mod;
                    inj.Handler = row;
                    inj.Priority = priority;
                    inj.TargetType = target;
                    inj.TargetAssembly = targetAssembly;
                    inj.WhenUsed = whenUsed;
                    mInjections.Add(inj);
                }
            }
        }
    }

    private static bool IsVoid(SigType t)
    {
        return t.Kind == SigKind.Prim && t.Element == 0x01;
    }

    private static string SimpleName(string full)
    {
        int at = full.LastIndexOfAny(new[] { '.', '/' });
        return at >= 0 ? full.Substring(at + 1) : full;
    }

    private static bool SameTypeName(string written, string actual)
    {
        return written == actual || written == SimpleName(actual);
    }

    private static bool ParamsMatch(string written, Module m, SigType[] ps)
    {
        string inner = written.Trim();
        if (inner.Length == 0)
            return ps.Length == 0;
        string[] parts = SplitTop(inner);
        if (parts.Length != ps.Length)
            return false;
        for (int i = 0; i < parts.Length; ++i)
            if (!SameTypeName(parts[i].Trim(), ps[i].Describe(m)))
                return false;
        return true;
    }

    private static string[] SplitTop(string s)
    {
        List<string> parts = new List<string>();
        int depth = 0;
        int start = 0;
        for (int i = 0; i < s.Length; ++i)
        {
            char c = s[i];
            if (c == '<' || c == '[')
                ++depth;
            else if (c == '>' || c == ']')
                --depth;
            else if (c == ',' && depth == 0)
            {
                parts.Add(s.Substring(start, i - start));
                start = i + 1;
            }
        }
        parts.Add(s.Substring(start));
        return parts.ToArray();
    }

    private string SelfName(TypeInfo owner)
    {
        int n = mGame.Image.RowCount(TableId.GenericParam);
        for (uint i = 1; i <= n; ++i)
            if (mGame.Image.Row(TableId.GenericParam, i)[2] == owner.Token)
                throw new WeaveException(owner.FullName + " is generic; mixins into generic types are not supported");
        return IsValueTypeToken(owner.Token) ? owner.FullName + "&" : owner.FullName;
    }

    private bool HandlerFits(Injection inj, uint target)
    {
        Module mm = inj.Mod.Module;
        MethodSig h = mm.MethodSignature(inj.Handler);
        MethodSig t = mGame.MethodSignature(target);
        TypeInfo owner = mGame.Types[(int)mGame.MethodOwner(target) - 1];
        List<string> expect = new List<string>();
        if (t.HasThis)
            expect.Add(SelfName(owner));
        if (inj.Kind == InjectionKind.Redirect)
            return true;
        for (int i = 0; i < t.Params.Length; ++i)
            expect.Add(t.Params[i].Describe(mGame));
        if (inj.Kind == InjectionKind.Overwrite)
        {
            if (h.Params.Length != expect.Count || h.Return.Describe(mm) != t.Return.Describe(mGame))
                return false;
            for (int i = 0; i < expect.Count; ++i)
                if (h.Params[i].Describe(mm) != expect[i] && !(i == 0 && t.HasThis && h.Params[0].Describe(mm) == "object"))
                    return false;
            return true;
        }
        int selfCount = t.HasThis ? 1 : 0;
        int tail = IsVoid(t.Return) ? 1 : 2;
        bool withArgs = h.Params.Length == expect.Count + tail;
        bool withoutArgs = h.Params.Length == selfCount + tail;
        if (!withArgs && !withoutArgs)
            return false;
        int checkCount = withArgs ? expect.Count : selfCount;
        for (int i = 0; i < checkCount; ++i)
            if (h.Params[i].Describe(mm) != expect[i] && !(i == 0 && t.HasThis && h.Params[0].Describe(mm) == "object"))
                return false;
        if (h.Params[checkCount].Describe(mm) != "Arc.CallbackInfo&")
            return false;
        if (tail == 2 && h.Params[checkCount + 1].Describe(mm) != t.Return.Describe(mGame) + "&")
            return false;
        return IsVoid(h.Return);
    }

    private uint ResolveTarget(Injection inj)
    {
        TypeInfo type = mGame.FindType(inj.TargetType);
        if (type == null)
            throw new WeaveException("target type " + inj.TargetType + " does not exist");
        string name = inj.Method;
        string sig = null;
        int paren = name.IndexOf('(');
        if (paren >= 0)
        {
            if (!name.EndsWith(")"))
                throw new WeaveException("bad method selector " + inj.Method);
            sig = name.Substring(paren + 1, name.Length - paren - 2);
            name = name.Substring(0, paren);
        }
        List<uint> named = new List<uint>();
        for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            if (mGame.MethodName(row) == name)
                named.Add(row);
        if (named.Count == 0)
            throw new WeaveException("method " + name + " is not on " + type.FullName);
        List<uint> chosen = new List<uint>();
        if (sig != null)
        {
            for (int i = 0; i < named.Count; ++i)
                if (ParamsMatch(sig, mGame, mGame.MethodSignature(named[i]).Params))
                    chosen.Add(named[i]);
        }
        else if (named.Count == 1)
            chosen.Add(named[0]);
        else
        {
            for (int i = 0; i < named.Count; ++i)
                if (HandlerFits(inj, named[i]))
                    chosen.Add(named[i]);
        }
        if (chosen.Count == 0)
            throw new WeaveException("no overload of " + type.FullName + "::" + name + " matches the handler");
        if (chosen.Count > 1)
            throw new WeaveException(type.FullName + "::" + name + " is overloaded; give its parameters, such as \"" + name + "(int)\"");
        uint target = chosen[0];
        if (!HandlerFits(inj, target))
            throw new WeaveException("handler signature does not fit " + mGame.MethodKey(target) + ExpectedShape(inj, target));
        return target;
    }

    private string ExpectedShape(Injection inj, uint target)
    {
        MethodSig t = mGame.MethodSignature(target);
        TypeInfo owner = mGame.Types[(int)mGame.MethodOwner(target) - 1];
        StringBuilder sb = new StringBuilder("; expected static ");
        if (inj.Kind == InjectionKind.Overwrite)
            sb.Append(t.Return.Describe(mGame));
        else if (inj.Kind == InjectionKind.Redirect)
            return "";
        else
            sb.Append("void");
        sb.Append(" (");
        bool first = true;
        if (t.HasThis)
        {
            sb.Append(SelfName(owner)).Append(" self");
            first = false;
        }
        for (int i = 0; i < t.Params.Length; ++i)
        {
            sb.Append(first ? "" : ", ").Append(t.Params[i].Describe(mGame));
            first = false;
        }
        if (inj.Kind == InjectionKind.Inject)
        {
            sb.Append(first ? "" : ", ").Append("ref Arc.CallbackInfo ci");
            if (!IsVoid(t.Return))
                sb.Append(", ref ").Append(t.Return.Describe(mGame)).Append(" result");
        }
        sb.Append(')');
        return sb.ToString();
    }

    public WeaveResult Weave()
    {
        WeaveResult result = new WeaveResult();
        result.Errors.AddRange(mErrors);
        Dictionary<uint, List<Injection>> byTarget = new Dictionary<uint, List<Injection>>();
        List<uint> order = new List<uint>();
        for (int i = 0; i < mInjections.Count; ++i)
        {
            Injection inj = mInjections[i];
            if (mClaims != null && !mClaims(inj))
                continue;
            try
            {
                if (inj.WhenUsed != null && !UsedByAnotherMod(inj))
                {
                    result.Unused.Add(inj);
                    continue;
                }
                uint mm = inj.Mod.Module.MethodFlags(inj.Handler);
                if ((mm & 0x10) == 0)
                    throw new WeaveException("handler must be static");
                if ((mm & 7) != 6)
                    throw new WeaveException("handler must be public");
                inj.TargetMethod = ResolveTarget(inj);
                if (!byTarget.TryGetValue(inj.TargetMethod, out List<Injection> list))
                {
                    list = new List<Injection>();
                    byTarget[inj.TargetMethod] = list;
                    order.Add(inj.TargetMethod);
                }
                list.Add(inj);
                result.Injections.Add(inj);
            }
            catch (WeaveException e)
            {
                result.Errors.Add(inj.Where + ": " + e.Message);
            }
        }
        for (int i = 0; i < order.Count; ++i)
        {
            uint target = order[i];
            List<Injection> list = byTarget[target];
            SortInjections(list);
            try
            {
                WeaveMethod(target, list);
                result.ChangedMethods.Add(target);
            }
            catch (WeaveException e)
            {
                result.Errors.Add(mGame.MethodKey(target) + ": " + e.Message);
            }
            catch (MetadataException e)
            {
                result.Errors.Add(mGame.MethodKey(target) + ": " + e.Message);
            }
        }
        if (mBoot != null)
        {
            try
            {
                WriteBootstrap(result.ChangedMethods);
            }
            catch (WeaveException e)
            {
                result.Errors.Add("bootstrap: " + e.Message);
            }
        }
        if (result.Errors.Count == 0)
            result.Image = mGame.Image.Write();
        return result;
    }

    private bool UsedByAnotherMod(Injection inj)
    {
        for (int w = 0; w < inj.WhenUsed.Count; ++w)
        {
            string member = inj.WhenUsed[w];
            int split = member.IndexOf("::", System.StringComparison.Ordinal);
            if (split <= 0)
                throw new WeaveException("WhenUsed needs \"Type::member\", got \"" + member + "\"");
            string type = member.Substring(0, split);
            string name = member.Substring(split + 2);
            for (int i = 0; i < mMods.Count; ++i)
                if (mMods[i] != inj.Mod && mMods[i].Module.ReferencesMember(type, name))
                    return true;
        }
        return false;
    }

    private void WriteBootstrap(List<uint> changed)
    {
        TypeInfo loader = mGame.FindType("Arc.ModLoader");
        if (loader == null)
            throw new WeaveException("Arc.ModLoader is not part of " + mGame.AssemblyName);
        uint boot = 0;
        uint bootEntrypoints = 0;
        uint register = 0;
        uint addEntrypoint = 0;
        uint setPaths = 0;
        for (uint row = loader.MethodStart; row < loader.MethodEnd; ++row)
        {
            string name = mGame.MethodName(row);
            int count = mGame.MethodSignature(row).Params.Length;
            if (name == "Bootstrap" && count == 0)
                boot = row;
            else if (name == "BootstrapEntrypoints" && count == 0)
                bootEntrypoints = row;
            else if (name == "Register" && count == 8)
                register = row;
            else if (name == "AddEntrypoint" && count == 3)
                addEntrypoint = row;
            else if (name == "SetPaths" && count == 2)
                setPaths = row;
        }
        if (boot == 0 || bootEntrypoints == 0 || register == 0 || addEntrypoint == 0 || setPaths == 0)
            throw new WeaveException("Arc.ModLoader is missing Bootstrap(), BootstrapEntrypoints(), Register(), AddEntrypoint() or SetPaths()");
        MethodBody body = new MethodBody { MaxStack = 8, InitLocals = false };
        MethodBody entries = new MethodBody { MaxStack = 3, InitLocals = false };
        if (mBootGameDir != null || mBootConfigDir != null)
        {
            body.Code.Add(Text(mBootGameDir ?? ""));
            body.Code.Add(Text(mBootConfigDir ?? ""));
            body.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, setPaths)));
        }
        for (int i = 0; i < mBoot.Count; ++i)
        {
            BootEntry e = mBoot[i];
            body.Code.Add(Text(e.Id));
            body.Code.Add(Text(e.Name));
            body.Code.Add(Text(e.Version));
            body.Code.Add(Text(e.Description));
            body.Code.Add(Text(e.Folder));
            body.Code.Add(Text(e.Authors ?? ""));
            body.Code.Add(Text(e.Icon ?? ""));
            body.Code.Add(Text(e.Depends ?? ""));
            body.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, register)));
            for (int p = 0; p < e.Entrypoints.Count; ++p)
            {
                entries.Code.Add(Text(e.Id));
                entries.Code.Add(Text(e.Entrypoints[p].Key));
                entries.Code.Add(Instr.Tok(OpCodes.Newobj, EntryCtor(e, e.Entrypoints[p].Key, e.Entrypoints[p].Value)));
                entries.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, addEntrypoint)));
            }
        }
        body.Code.Add(Instr.Op(OpCodes.Ret));
        entries.Code.Add(Instr.Op(OpCodes.Ret));
        mGame.Image.SetBody(boot, body.Encode());
        mGame.Image.SetBody(bootEntrypoints, entries.Encode());
        changed.Add(boot);
        changed.Add(bootEntrypoints);
    }

    private Instr Text(string s)
    {
        if (s == null)
            return Instr.Op(OpCodes.Ldnull);
        return Instr.Tok(OpCodes.Ldstr, mGame.Image.AddUserString(s));
    }

    private static string EntrypointInterface(string key)
    {
        if (key == "main")
            return "Arc.ModInitializer";
        if (key == "client")
            return "Arc.ClientModInitializer";
        if (key == "server")
            return "Arc.DedicatedServerModInitializer";
        return null;
    }

    private static bool Implements(Module m, TypeInfo type, string iface)
    {
        for (int depth = 0; type != null && depth < 64; ++depth)
        {
            int n = m.Image.RowCount(TableId.InterfaceImpl);
            for (uint i = 1; i <= n; ++i)
            {
                uint[] r = m.Image.Row(TableId.InterfaceImpl, i);
                if (Token.Row(r[0]) == type.Row && m.TypeName(r[1]) == iface)
                    return true;
            }
            if (Token.IsNil(type.Extends) || Token.Table(type.Extends) != TableId.TypeDef)
                return false;
            type = m.TypeOf(type.Extends);
        }
        return false;
    }

    private uint EntryCtor(BootEntry e, string key, string typeName)
    {
        Module m = null;
        for (int i = 0; i < mMods.Count; ++i)
            if (mMods[i].Module.Image == e.Assembly)
                m = mMods[i].Module;
        if (m == null)
            m = new Module(e.Assembly);
        TypeInfo type = m.FindType(typeName);
        if (type == null || type.IsAbstract)
            throw new WeaveException(e.Id + ": " + key + " entrypoint " + typeName + " is not a concrete class in its assembly");
        string iface = EntrypointInterface(key);
        if (iface != null && !Implements(m, type, iface))
            throw new WeaveException(e.Id + ": " + key + " entrypoint " + typeName + " does not implement " + iface);
        for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            if (m.MethodName(row) == ".ctor" && m.MethodSignature(row).Params.Length == 0 && (m.MethodFlags(row) & 7) == 6)
                return mImport.ImportMethod(m, row);
        throw new WeaveException(e.Id + ": " + key + " entrypoint " + typeName + " has no public parameterless constructor");
    }

    private static void SortInjections(List<Injection> list)
    {
        for (int i = 1; i < list.Count; ++i)
        {
            Injection x = list[i];
            int j = i - 1;
            while (j >= 0 && Compare(list[j], x) > 0)
            {
                list[j + 1] = list[j];
                --j;
            }
            list[j + 1] = x;
        }
    }

    private static int Compare(Injection a, Injection b)
    {
        if (a.Priority != b.Priority)
            return a.Priority < b.Priority ? -1 : 1;
        if (a.Mod.Order != b.Mod.Order)
            return a.Mod.Order < b.Mod.Order ? -1 : 1;
        if (a.Handler != b.Handler)
            return a.Handler < b.Handler ? -1 : 1;
        return 0;
    }

    private void EnsureCallbackRefs()
    {
        if (mCallbackType != 0)
            return;
        mCallbackType = mImport.ExternalType("Arc.Runtime", "Arc.CallbackInfo");
        if (Token.Table(mCallbackType) == TableId.TypeDef)
            mCancelledField = mImport.LocalField(mCallbackType, "Cancelled");
        else
            mCancelledField = mImport.MemberRef(mCallbackType, "Cancelled", new byte[] { 0x06, 0x02 });
    }

    private sealed class Ctx
    {
        public MethodBody Body;
        public List<SigType> Locals;
        public MethodSig Sig;
        public int ArgCount;
        public int CallbackLocal = -1;
        public int ResultLocal = -1;
        public int ExtraStack;
        public List<Instr> Epilogue;
    }

    private int AddLocal(Ctx c, SigType t)
    {
        c.Locals.Add(t);
        return c.Locals.Count - 1;
    }

    private int CallbackLocal(Ctx c)
    {
        if (c.CallbackLocal < 0)
        {
            EnsureCallbackRefs();
            c.CallbackLocal = AddLocal(c, new SigType { Kind = SigKind.ValueType, Token = mCallbackType });
        }
        return c.CallbackLocal;
    }

    private int ResultLocal(Ctx c)
    {
        if (c.ResultLocal < 0)
            c.ResultLocal = AddLocal(c, c.Sig.Return);
        return c.ResultLocal;
    }

    private void WeaveMethod(uint target, List<Injection> list)
    {
        Image image = mGame.Image;
        uint[] row = image.Row(TableId.MethodDef, target);
        if (row[0] == 0)
            throw new WeaveException("method has no body");
        Ctx c = new Ctx();
        c.Body = MethodBody.Read(image, row[0]);
        c.Locals = LocalSig.Read(image, c.Body.LocalSig);
        c.Sig = mGame.MethodSignature(target);
        c.ArgCount = c.Sig.Params.Length + (c.Sig.HasThis ? 1 : 0);
        int originalLocals = c.Locals.Count;

        Injection overwrite = null;
        for (int i = 0; i < list.Count; ++i)
            if (list[i].Kind == InjectionKind.Overwrite)
            {
                if (overwrite != null)
                    throw new WeaveException("overwritten by both " + overwrite.Mod.Id + " and " + list[i].Mod.Id);
                overwrite = list[i];
            }
        if (overwrite != null)
            ApplyOverwrite(c, overwrite);

        List<Instr> rets = new List<Instr>();
        for (int i = 0; i < c.Body.Code.Count; ++i)
            if (c.Body.Code[i].Code == OpCodes.Ret)
                rets.Add(c.Body.Code[i]);

        for (int i = 0; i < list.Count; ++i)
            if (list[i].Kind == InjectionKind.Redirect)
                ApplyCallSite(c, list[i]);
        for (int i = 0; i < list.Count; ++i)
            if (list[i].Kind == InjectionKind.Inject && list[i].At == At.Invoke)
                ApplyCallSite(c, list[i]);
        for (int i = 0; i < list.Count; ++i)
        {
            Injection inj = list[i];
            if (inj.Kind != InjectionKind.Inject || (inj.At != At.Return && inj.At != At.Tail))
                continue;
            if (rets.Count == 0)
                throw new WeaveException("method never returns");
            if (inj.At == At.Tail)
                ApplyReturn(c, inj, rets[rets.Count - 1]);
            else
                for (int r = 0; r < rets.Count; ++r)
                    ApplyReturn(c, inj, rets[r]);
        }
        List<Instr> head = new List<Instr>();
        for (int i = 0; i < list.Count; ++i)
            if (list[i].Kind == InjectionKind.Inject && list[i].At == At.Head)
                EmitHead(c, list[i], head);
        c.Body.Code.InsertRange(0, head);
        if (c.Epilogue != null)
        {
            Instr end = c.Body.EndMarker;
            if (end != null)
            {
                for (int i = 0; i < c.Body.Clauses.Count; ++i)
                {
                    EhClause cl = c.Body.Clauses[i];
                    if (cl.TryEnd == end)
                        cl.TryEnd = c.Epilogue[0];
                    if (cl.HandlerEnd == end)
                        cl.HandlerEnd = c.Epilogue[0];
                }
                for (int i = 0; i < c.Body.Code.Count; ++i)
                    if (c.Body.Code[i].Target == end)
                        c.Body.Code[i].Target = c.Epilogue[0];
                c.Body.EndMarker = null;
            }
            c.Body.Code.AddRange(c.Epilogue);
        }

        if (c.Locals.Count != originalLocals)
        {
            c.Body.LocalSig = mImport.StandAloneSig(LocalSig.Write(c.Locals, x => x));
            c.Body.InitLocals = true;
        }
        c.Body.MaxStack = c.Body.MaxStack + c.ExtraStack + 4;
        c.Body.Invalidate();
        image.SetBody(target, c.Body.Encode());
    }

    private void LoadArgs(Ctx c, List<Instr> code)
    {
        for (int a = 0; a < c.ArgCount; ++a)
            code.Add(Instr.Int(OpCodes.Ldarg, a));
    }

    private int HandlerArgShape(Injection inj, out bool withArgs)
    {
        MethodSig h = inj.Mod.Module.MethodSignature(inj.Handler);
        MethodSig t = mGame.MethodSignature(inj.TargetMethod);
        int tail = IsVoid(t.Return) ? 1 : 2;
        int all = t.Params.Length + (t.HasThis ? 1 : 0);
        withArgs = h.Params.Length == all + tail;
        return h.Params.Length;
    }

    private void EmitHandlerCall(Ctx c, Injection inj, List<Instr> code)
    {
        HandlerArgShape(inj, out bool withArgs);
        if (withArgs)
            LoadArgs(c, code);
        else if (c.Sig.HasThis)
            code.Add(Instr.Int(OpCodes.Ldarg, 0));
        code.Add(Instr.Int(OpCodes.Ldloca, CallbackLocal(c)));
        if (!IsVoid(c.Sig.Return))
            code.Add(Instr.Int(OpCodes.Ldloca, ResultLocal(c)));
        code.Add(Instr.Tok(OpCodes.Call, mImport.ImportMethod(inj.Mod.Module, inj.Handler)));
        c.ExtraStack = System.Math.Max(c.ExtraStack, c.ArgCount + 2);
    }

    private void ResetCallback(Ctx c, List<Instr> code)
    {
        code.Add(Instr.Int(OpCodes.Ldloca, CallbackLocal(c)));
        code.Add(Instr.Int(OpCodes.LdcI4, 0));
        code.Add(Instr.Tok(OpCodes.Stfld, mCancelledField));
    }

    private void EmitCancelCheck(Ctx c, List<Instr> code, Instr resume)
    {
        code.Add(Instr.Int(OpCodes.Ldloca, CallbackLocal(c)));
        code.Add(Instr.Tok(OpCodes.Ldfld, mCancelledField));
        code.Add(Instr.Jump(OpCodes.Brfalse, resume));
        if (c.Epilogue == null)
        {
            c.Epilogue = new List<Instr>();
            if (!IsVoid(c.Sig.Return))
                c.Epilogue.Add(Instr.Int(OpCodes.Ldloc, ResultLocal(c)));
            c.Epilogue.Add(Instr.Op(OpCodes.Ret));
        }
        code.Add(Instr.Jump(OpCodes.Leave, c.Epilogue[0]));
    }

    private void EmitHead(Ctx c, Injection inj, List<Instr> head)
    {
        List<Instr> code = new List<Instr>();
        ResetCallback(c, code);
        EmitHandlerCall(c, inj, code);
        Instr resume = Instr.Op(OpCodes.Nop);
        EmitCancelCheck(c, code, resume);
        code.Add(resume);
        head.AddRange(code);
    }

    private void ApplyReturn(Ctx c, Injection inj, Instr ret)
    {
        List<Instr> code = new List<Instr>();
        if (!IsVoid(c.Sig.Return))
            code.Add(Instr.Int(OpCodes.Stloc, ResultLocal(c)));
        ResetCallback(c, code);
        EmitHandlerCall(c, inj, code);
        if (!IsVoid(c.Sig.Return))
            code.Add(Instr.Int(OpCodes.Ldloc, ResultLocal(c)));
        InsertBefore(c.Body, ret, code, true);
    }

    private void ApplyOverwrite(Ctx c, Injection inj)
    {
        List<Instr> code = new List<Instr>();
        LoadArgs(c, code);
        code.Add(Instr.Tok(OpCodes.Call, mImport.ImportMethod(inj.Mod.Module, inj.Handler)));
        code.Add(Instr.Op(OpCodes.Ret));
        c.Body.Code = code;
        c.Body.Clauses.Clear();
        c.Body.EndMarker = null;
        c.ExtraStack = System.Math.Max(c.ExtraStack, c.ArgCount);
    }

    private static void InsertBefore(MethodBody body, Instr at, List<Instr> code, bool retarget)
    {
        if (code.Count == 0)
            return;
        int index = body.Code.IndexOf(at);
        if (index < 0)
            throw new WeaveException("insertion point vanished");
        Instr first = code[0];
        if (retarget)
        {
            for (int i = 0; i < body.Code.Count; ++i)
            {
                Instr ins = body.Code[i];
                if (ins.Target == at)
                    ins.Target = first;
                if (ins.Targets != null)
                    for (int k = 0; k < ins.Targets.Length; ++k)
                        if (ins.Targets[k] == at)
                            ins.Targets[k] = first;
            }
            for (int i = 0; i < body.Clauses.Count; ++i)
            {
                EhClause cl = body.Clauses[i];
                if (cl.TryStart == at)
                    cl.TryStart = first;
                if (cl.HandlerStart == at)
                    cl.HandlerStart = first;
                if (cl.FilterStart == at)
                    cl.FilterStart = first;
                if (cl.TryEnd == at)
                    cl.TryEnd = first;
                if (cl.HandlerEnd == at)
                    cl.HandlerEnd = first;
            }
        }
        body.Code.InsertRange(index, code);
    }

    private sealed class CallTarget
    {
        public string Owner;
        public string Name;
        public string Params;
    }

    private static CallTarget ParseCallTarget(string text)
    {
        int sep = text.IndexOf("::");
        if (sep < 0)
            throw new WeaveException("call target must be written Type::method, got " + text);
        CallTarget t = new CallTarget { Owner = text.Substring(0, sep) };
        string rest = text.Substring(sep + 2);
        int paren = rest.IndexOf('(');
        if (paren >= 0)
        {
            if (!rest.EndsWith(")"))
                throw new WeaveException("bad call target " + text);
            t.Params = rest.Substring(paren + 1, rest.Length - paren - 2);
            rest = rest.Substring(0, paren);
        }
        t.Name = rest;
        return t;
    }

    private void CalleeOf(uint token, out string owner, out string name, out MethodSig sig, out uint ownerToken)
    {
        Image image = mGame.Image;
        TableId t = Token.Table(token);
        if (t == TableId.MethodSpec)
            token = image.Row(token)[0];
        t = Token.Table(token);
        if (t == TableId.MethodDef)
        {
            TypeInfo o = mGame.Types[(int)mGame.MethodOwner(Token.Row(token)) - 1];
            owner = o.FullName;
            ownerToken = o.Token;
            name = mGame.MethodName(Token.Row(token));
            sig = mGame.MethodSignature(Token.Row(token));
            return;
        }
        if (t == TableId.MemberRef)
        {
            uint[] r = image.Row(token);
            ownerToken = r[0];
            TableId pt = Token.Table(r[0]);
            if (pt == TableId.TypeSpec)
            {
                BlobReader b = image.Blob(image.Row(r[0])[0]);
                SigType spec = SigType.Read(ref b);
                owner = spec.Kind == SigKind.GenericInst ? mGame.TypeName(spec.Inner.Token) : spec.Describe(mGame);
            }
            else
                owner = mGame.TypeName(r[0]);
            name = image.String(r[1]);
            BlobReader s = image.Blob(r[2]);
            sig = MethodSig.Read(ref s);
            return;
        }
        throw new WeaveException("unexpected call operand");
    }

    private void ApplyCallSite(Ctx c, Injection inj)
    {
        if (inj.Target == null)
            throw new WeaveException("an Invoke injection needs Target = \"Type::method\"");
        CallTarget want = ParseCallTarget(inj.Target);
        List<Instr> sites = new List<Instr>();
        for (int i = 0; i < c.Body.Code.Count; ++i)
        {
            Instr ins = c.Body.Code[i];
            if (ins.Code != OpCodes.Call && ins.Code != OpCodes.Callvirt && ins.Code != OpCodes.Newobj)
                continue;
            CalleeOf(ins.TokenValue, out string owner, out string name, out MethodSig sig, out _);
            if (!SameTypeName(want.Owner, owner) || want.Name != name)
                continue;
            if (want.Params != null && !ParamsMatch(want.Params, mGame, sig.Params))
                continue;
            sites.Add(ins);
        }
        if (sites.Count == 0)
            throw new WeaveException("no call to " + inj.Target + " in the target method");
        if (inj.Ordinal >= sites.Count)
            throw new WeaveException("only " + sites.Count + " calls to " + inj.Target + ", Ordinal " + inj.Ordinal + " is out of range");
        for (int s = 0; s < sites.Count; ++s)
        {
            if (inj.Ordinal >= 0 && s != inj.Ordinal)
                continue;
            if (inj.Kind == InjectionKind.Redirect)
                Redirect(c, inj, sites[s]);
            else
                InjectAtCall(c, inj, sites[s]);
        }
    }

    private void Redirect(Ctx c, Injection inj, Instr site)
    {
        int index = c.Body.Code.IndexOf(site);
        if (index > 0 && c.Body.Code[index - 1].Code == OpCodes.Constrained)
            throw new WeaveException("a constrained call cannot be redirected");
        CalleeOf(site.TokenValue, out string owner, out _, out MethodSig sig, out _);
        Module mm = inj.Mod.Module;
        MethodSig h = mm.MethodSignature(inj.Handler);
        bool newobj = site.Code == OpCodes.Newobj;
        int expectCount = sig.Params.Length + (sig.HasThis && !newobj ? 1 : 0);
        if (h.Params.Length != expectCount)
            throw new WeaveException("redirect handler takes " + h.Params.Length + " parameters, the call passes " + expectCount);
        string ret = newobj ? owner : sig.Return.Describe(mGame);
        if (h.Return.Describe(mm) != ret && !IsGenericPlaceholder(ret))
            throw new WeaveException("redirect handler must return " + ret);
        int offset = expectCount - sig.Params.Length;
        for (int i = 0; i < sig.Params.Length; ++i)
        {
            string passed = sig.Params[i].Describe(mGame);
            string taken = h.Params[i + offset].Describe(mm);
            if (taken != passed && !IsGenericPlaceholder(passed))
                throw new WeaveException("redirect handler parameter " + (i + offset + 1) + " is " + taken + ", the call passes " + passed);
        }
        site.Code = OpCodes.Call;
        site.Value = mImport.ImportMethod(mm, inj.Handler);
        c.ExtraStack = System.Math.Max(c.ExtraStack, 1);
    }

    private static bool IsGenericPlaceholder(string type)
    {
        return type.IndexOf('!') >= 0;
    }

    private bool IsValueTypeToken(uint token)
    {
        if (Token.Table(token) != TableId.TypeDef)
            return false;
        TypeInfo t = mGame.TypeOf(token);
        if (Token.IsNil(t.Extends))
            return false;
        string b = mGame.TypeName(t.Extends);
        return (b == "System.ValueType" || b == "System.Enum") && t.FullName != "System.Enum";
    }

    private bool InHandlerThatCannotLeave(MethodBody body, Instr site)
    {
        int at = body.Code.IndexOf(site);
        for (int i = 0; i < body.Clauses.Count; ++i)
        {
            EhClause cl = body.Clauses[i];
            int hs = IndexOrEnd(body, cl.HandlerStart), he = IndexOrEnd(body, cl.HandlerEnd);
            if ((cl.Flags == 2 || cl.Flags == 4) && at >= hs && at < he)
                return true;
            if (cl.FilterStart != null)
            {
                int fs = IndexOrEnd(body, cl.FilterStart);
                if (at >= fs && at < hs)
                    return true;
            }
        }
        return false;
    }

    private static int IndexOrEnd(MethodBody body, Instr ins)
    {
        if (ins == body.EndMarker)
            return body.Code.Count;
        int i = body.Code.IndexOf(ins);
        return i < 0 ? body.Code.Count : i;
    }

    private void InjectAtCall(Ctx c, Injection inj, Instr site)
    {
        bool canLeave = !InHandlerThatCannotLeave(c.Body, site);
        List<Instr> code = new List<Instr>();
        ResetCallback(c, code);
        EmitHandlerCall(c, inj, code);
        Instr resume = Instr.Op(OpCodes.Nop);
        if (canLeave)
            EmitCancelCheck(c, code, resume);
        else
            EmitCancelRefusal(c, code, inj, resume);
        code.Add(resume);
        if (!inj.After)
        {
            InsertBefore(c.Body, site, code, true);
            return;
        }
        int index = c.Body.Code.IndexOf(site);
        c.Body.Code.InsertRange(index + 1, code);
    }

    private uint mRefusalCtor;

    private void EmitCancelRefusal(Ctx c, List<Instr> code, Injection inj, Instr resume)
    {
        if (mRefusalCtor == 0)
        {
            uint ex = mImport.ExternalType("System.Runtime", "System.InvalidOperationException");
            mRefusalCtor = mImport.MemberRef(ex, ".ctor", new byte[] { 0x20, 0x01, 0x01, 0x0E });
        }
        code.Add(Instr.Int(OpCodes.Ldloca, CallbackLocal(c)));
        code.Add(Instr.Tok(OpCodes.Ldfld, mCancelledField));
        code.Add(Instr.Jump(OpCodes.Brfalse, resume));
        code.Add(Instr.Tok(OpCodes.Ldstr, mGame.Image.AddUserString(inj.Where + " cancelled inside a finally or filter block, where the method cannot return")));
        code.Add(Instr.Tok(OpCodes.Newobj, mRefusalCtor));
        code.Add(Instr.Op(OpCodes.Throw));
    }
}
