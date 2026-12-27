using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace LibrarySelfTest;

internal static class ThreadCalls
{
    public static void Run()
    {
        Results.Add("Thread join", () =>
        {
            int value = 0;
            var thread = new Thread(() => value = 5);
            thread.Start();
            thread.Join();
            return value;
        });
        Results.Add("Task result", () => Task.Run(() => 5).Result);
        Results.Add("Task exception",
            () => Task.Run(int () => throw new InvalidOperationException())
                .ContinueWith(task => task.Exception.InnerException.GetType().Name).Result);
        Results.Add("async await", () => Task.Run(async () =>
        {
            await Task.Delay(5);
            return 6;
        }).Result);
        Results.Add("Task when all", () =>
        {
            int total = 0;
            var tasks = new List<Task>();
            for (int i = 1; i <= 8; ++i)
            {
            int number = i;
            tasks.Add(Task.Run(() => Interlocked.Add(ref total, number)));
            }
            
            Task.WaitAll(tasks.ToArray());
            return total;
        });
        Results.Add("Interlocked", () =>
        {
            long value = 1;
            Interlocked.Exchange(ref value, 5);
            Interlocked.CompareExchange(ref value, 9, 5);
            return Interlocked.Increment(ref value);
        });
        Results.Add("SemaphoreSlim", () => new SemaphoreSlim(1).Wait(5));
        Results.Add("ManualResetEventSlim", () =>
        {
            var ready = new ManualResetEventSlim();
            Task.Run(ready.Set);
            return ready.Wait(2000);
        });
        Results.Add("Channel", () =>
        {
            Channel<int> channel = Channel.CreateUnbounded<int>();
            Task.Run(() => channel.Writer.TryWrite(4));
            return channel.Reader.ReadAsync().AsTask().Result;
        });
        Results.Add("CancellationToken", () =>
        {
            var source = new CancellationTokenSource();
            source.Cancel();
            source.Token.ThrowIfCancellationRequested();
            return 0;
        });
        Results.Add("ThreadLocal", () => new ThreadLocal<int>(() => 3).Value);
        Results.Add("Timer", () =>
        {
            var fired = new ManualResetEventSlim();
            using var timer = new Timer(_ => fired.Set(), null, 5, Timeout.Infinite);
            return fired.Wait(2000);
        });
        Results.Add("ReaderWriterLockSlim", () =>
        {
            var gate = new ReaderWriterLockSlim();
            gate.EnterReadLock();
            gate.ExitReadLock();
            return gate.TryEnterWriteLock(5);
        });
    }
}
