using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

internal sealed class CrashSection
{
    private const string Platform = "ConsolesForever.Platform.Pc";

    private static Action<Exception> s_write;

    private readonly LoadPlan _plan;
    private readonly ModAssemblies _assemblies;
    private readonly List<Injection> _injections;
    private Exception _crash;

    private CrashSection(LoadPlan plan, ModAssemblies assemblies, List<Injection> injections)
    {
        _plan = plan;
        _assemblies = assemblies;
        _injections = injections;
    }

    public static void Add(GameContext context, LoadPlan plan, ModAssemblies assemblies, List<Injection> injections)
    {
        Type report = context.LoadFromAssemblyName(new AssemblyName(Platform)).GetType(Platform + ".PcCrashReport");
        MethodInfo add = report?.GetMethod("AddSection", new[] { typeof(string), typeof(Action<StringBuilder>) });
        MethodInfo name = report?.GetMethod("SetMods",
            new[] { typeof(Func<string, string>), typeof(IReadOnlyList<string>) });
        s_write = report?.GetMethod("Write", new[] { typeof(Exception) })?.CreateDelegate<Action<Exception>>();
        if (add == null || name == null)
        {
            Log.Warn("arcloader", "This game build cannot name mods in crash reports");
            return;
        }

        var section = new CrashSection(plan, assemblies, injections);
        AppDomain.CurrentDomain.UnhandledException += section.Remember;
        add.CreateDelegate<Action<string, Action<StringBuilder>>>()("Mods", section.Write);
        name.CreateDelegate<Action<Func<string, string>, IReadOnlyList<string>>>()(section.Label, section.Labels());
    }

    public static void Write(Exception error)
    {
        s_write?.Invoke(error);
    }

    private string Label(string assembly)
    {
        string owner = _assemblies.Owner(assembly);
        ModEntry mod = owner == null ? null : _plan.Mods.Find(entry => entry.Manifest.Id == owner);
        return (mod?.Parent ?? mod)?.Label;
    }

    private List<string> Labels()
    {
        var labels = new List<string>();
        foreach (ModEntry mod in _plan.Mods)
            if (mod.Parent == null)
                labels.Add(mod.Label);
        return labels;
    }

    private void Remember(object sender, UnhandledExceptionEventArgs args)
    {
        _crash = args.ExceptionObject as Exception;
    }

    private void Write(StringBuilder report)
    {
        report.Append("ArcLoader ").Append(ArcVersion.Value).Append('\n');
        var running = new SortedSet<string>(StringComparer.Ordinal);
        var hooks = new SortedSet<string>(StringComparer.Ordinal);
        for (Exception error = _crash; error != null; error = error.InnerException)
            foreach (StackFrame frame in new StackTrace(error).GetFrames())
                Inspect(frame.GetMethod(), running, hooks);
        if (running.Count > 0)
            report.Append("Mod code in the stack trace: ").AppendJoin(", ", running).Append('\n');
        foreach (string hook in hooks)
            report.Append("Changed method in the stack trace: ").Append(hook).Append('\n');
        report.Append("Loaded mods:\n");
        foreach (ModEntry mod in _plan.Mods)
            report.Append("  ").Append(mod.Manifest.Id).Append(' ').Append(mod.Manifest.Version)
                .Append(mod.BuiltIn ? ", built in" : " from " + Path.GetFileName(mod.Folder.TrimEnd('/'))).Append('\n');
    }

    private void Inspect(MethodBase method, SortedSet<string> running, SortedSet<string> hooks)
    {
        Type type = method?.DeclaringType;
        if (type == null)
            return;
        string owner = _assemblies.Owner(type.Assembly.GetName().Name);
        if (owner != null)
            running.Add(owner);
        foreach (Injection injection in _injections)
            if (injection.MatchCount > 0 && injection.Method == method.Name && injection.TargetType == type.FullName)
                hooks.Add(type.FullName + "::" + method.Name + " by " + injection.Mod.Id);
    }
}
