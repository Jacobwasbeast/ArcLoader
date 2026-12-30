using System.Collections.Generic;

namespace Arc;

public static class ModLoader
{
    public static readonly List<string> Calls = new List<string>();

    public static void Bootstrap()
    {
    }

    public static void BootstrapEntrypoints()
    {
    }

    public static void Register(string id, string name, string version, string description, string folder, string authors, string icon, string depends)
    {
        Calls.Add("register " + id + " " + folder + " " + icon + " " + depends.Replace('\t', ' '));
    }

    public static void Provide(string id, string alias)
    {
        Calls.Add("provide " + id + " " + alias);
    }

    public static void SetPlatform(string platform)
    {
        Calls.Add("platform " + platform);
    }

    public static void SetDetails(string id, string contributors, string parent, string license, string contact, string custom)
    {
        Calls.Add("details " + id + " " + contributors + " " + parent + " " + license + " " + contact.Replace('\t', ' ') + " " + custom);
    }

    public static void SetOlderGame(string id, string version)
    {
        Calls.Add("older " + id + " " + version);
    }

    public static void AddEntrypoint(string id, string key, object instance)
    {
        Calls.Add("entrypoint " + id + " " + key + " " + instance.GetType().Name);
    }

    public static void SetPaths(string gameDir, string configDir)
    {
        Calls.Add("paths " + gameDir + " " + configDir);
    }
}
