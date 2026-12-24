using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Arc.Metadata;
using Arc.Mixin;

namespace Arc.Tests;

public sealed class WovenFixture : IDisposable
{
    public readonly Assembly Target;
    public readonly Assembly Mod;
    public readonly WeaveResult Result;
    private readonly AssemblyLoadContext mContext;

    private sealed class Context : AssemblyLoadContext
    {
        private readonly Dictionary<string, Assembly> mKnown = new Dictionary<string, Assembly>();

        public Context() : base("arc-tests", true)
        {
        }

        public void Know(Assembly a)
        {
            mKnown[a.GetName().Name] = a;
        }

        protected override Assembly Load(AssemblyName name)
        {
            return mKnown.TryGetValue(name.Name, out Assembly a) ? a : null;
        }
    }

    public WovenFixture()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "fixtures");
        byte[] target = File.ReadAllBytes(Path.Combine(dir, "Arc.Tests.Target.dll"));
        byte[] mod = File.ReadAllBytes(Path.Combine(dir, "Arc.Tests.Mod.dll"));
        Weaver weaver = new Weaver(Image.Read("Arc.Tests.Target", target));
        weaver.AddMod("tests", Image.Read("Arc.Tests.Mod", mod));
        weaver.SetLoaded(new[] { "tests", "partner" });
        Result = weaver.Weave();
        if (!Result.Ok)
            throw new Exception(string.Join("\n", Result.Errors));
        Context context = new Context();
        mContext = context;
        Target = context.LoadFromStream(new MemoryStream(Result.Image));
        context.Know(Target);
        Mod = context.LoadFromStream(new MemoryStream(mod));
        context.Know(Mod);
    }

    public object New(string type, params object[] args)
    {
        return Activator.CreateInstance(Target.GetType("Arc.Tests.Target." + type, true), args);
    }

    public object Call(object obj, string method, params object[] args)
    {
        Type[] types = new Type[args.Length];
        for (int i = 0; i < args.Length; ++i)
            types[i] = args[i].GetType();
        MethodInfo m = obj.GetType().GetMethod(method, types);
        try
        {
            return m.Invoke(obj, args);
        }
        catch (TargetInvocationException e)
        {
            throw e.InnerException;
        }
    }

    public object CallStatic(string type, string method, params object[] args)
    {
        MethodInfo m = Target.GetType("Arc.Tests.Target." + type, true).GetMethod(method);
        return m.Invoke(null, args);
    }

    public List<string> Events => (List<string>)Mod.GetType("Arc.Tests.Mod.Record", true).GetField("Events").GetValue(null);

    public void Dispose()
    {
        mContext.Unload();
    }
}
