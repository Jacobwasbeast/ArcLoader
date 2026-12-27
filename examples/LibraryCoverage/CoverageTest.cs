using Arc;
using LibrarySelfTest;

namespace LibraryCoverage;

public sealed class CoverageTest : IClientModInitializer
{
    public void OnInitializeClient()
    {
        Log.Info(Results.LogName, "started");
        Coverage.Run();
        Log.Info(Results.LogName, "finished " + Results.Count);
    }
}
