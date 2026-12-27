using Arc;

namespace LibrarySelfTest;

public sealed class SelfTest : IClientModInitializer
{
    public void OnInitializeClient()
    {
        Log.Info(Results.LogName, "started");
        VectorCalls.Run();
        MemoryCalls.Run();
        NumberCalls.Run();
        ByteOrderCalls.Run();
        TextCalls.Run();
        CollectionCalls.Run();
        QueryCalls.Run();
        TypeCalls.Run();
        TimeCalls.Run();
        StreamCalls.Run();
        ThreadCalls.Run();
        Log.Info(Results.LogName, "finished " + Results.Count);
    }
}
