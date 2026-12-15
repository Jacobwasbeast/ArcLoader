using System.Collections.Generic;

namespace Arc;

public sealed class ModMetadata
{
    private readonly string mId;
    private readonly Version mVersion;
    private readonly string mName;
    private readonly string mDescription;
    private readonly List<Person> mAuthors;
    private readonly string mIcon;
    private readonly List<ModDependency> mDependencies;

    internal ModMetadata(string id, string name, string version, string description, List<Person> authors, string icon, List<ModDependency> dependencies)
    {
        mIcon = string.IsNullOrEmpty(icon) ? null : icon;
        mDependencies = dependencies;
        mId = id;
        mName = name ?? id;
        mVersion = new Version(version);
        mDescription = description ?? "";
        mAuthors = authors;
    }

    public string getId()
    {
        return mId;
    }

    public Version getVersion()
    {
        return mVersion;
    }

    public string getName()
    {
        return mName;
    }

    public string getDescription()
    {
        return mDescription;
    }

    public string getIconPath()
    {
        return mIcon;
    }

    public List<Person> getAuthors()
    {
        return new List<Person>(mAuthors);
    }

    public List<ModDependency> getDependencies()
    {
        List<ModDependency> copy = new List<ModDependency>(mDependencies.Count);
        for (int i = 0; i < mDependencies.Count; ++i)
            copy.Add(mDependencies[i]);
        return copy;
    }
}
