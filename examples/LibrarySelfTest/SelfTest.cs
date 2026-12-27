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
        SystemCalls.Run();
        TimeCalls.Run();
        LoopCalls.Run();
        StreamCalls.Run();
        FileCalls.Run();
        ThreadCalls.Run();
        Log.Info(Results.LogName, "finished " + Results.Count);
    }
}
