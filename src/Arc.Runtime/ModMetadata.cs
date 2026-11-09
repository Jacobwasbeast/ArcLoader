using System.Collections.Generic;

namespace Arc;

public sealed class ModMetadata
{
    private readonly string mId;
    private readonly Version mVersion;
    private readonly string mName;
    private readonly string mDescription;
    private readonly List<Person> mAuthors;

    internal ModMetadata(string id, string name, string version, string description, List<Person> authors)
    {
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

    public List<Person> getAuthors()
    {
        return new List<Person>(mAuthors);
    }
}
