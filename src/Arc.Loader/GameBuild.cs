namespace Arc.Loader;

public static class GameBuild
{
    public static string Id(string revision, int modified)
    {
        if (string.IsNullOrEmpty(revision))
            return null;
        return modified == 0 ? revision : revision + "-modified";
    }
}
