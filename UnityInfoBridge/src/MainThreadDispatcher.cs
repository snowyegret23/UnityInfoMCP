using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace UnityInfoBridge
{
    internal static class MainThreadDispatcher
    {
        private sealed class Work
        {
            public Func<object> Callback;
            public object Result;
            public Exception Error;
            public bool Done;
        }

        private static readonly LinkedList<Work> Queue = new LinkedList<Work>();
        private static readonly object Sync = new object();
        private static volatile int _mainThreadId;

        public static void Initialize()
        {
            _mainThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        public static object Invoke(Func<object> callback, int timeoutMs)
        {
            if (_mainThreadId == 0)
                throw new InvalidOperationException("The Unity main-thread dispatcher is not initialized.");
            if (Thread.CurrentThread.ManagedThreadId == _mainThreadId)
                return callback();

            var work = new Work { Callback = callback };
            var clock = Stopwatch.StartNew();
            lock (Sync)
            {
                var node = Queue.AddLast(work);
                while (!work.Done)
                {
                    var remaining = (long)timeoutMs - clock.ElapsedMilliseconds;
                    if (remaining <= 0)
                    {
                        if (node.List != null)
                        {
                            Queue.Remove(node);
                            throw new TimeoutException("Main thread call timed out before execution and was cancelled.");
                        }
                        throw new TimeoutException("Main thread call timed out after execution started; it may still complete.");
                    }
                    Monitor.Wait(Sync, (int)remaining);
                }

                if (work.Error != null)
                    throw work.Error;
                return work.Result;
            }
        }

        public static void Pump()
        {
            if (_mainThreadId != Thread.CurrentThread.ManagedThreadId)
                throw new InvalidOperationException("Only the Unity main thread may pump queued work.");

            // Do not let a busy connection monopolize frames indefinitely.
            for (int i = 0; i < 32; i++)
            {
                Work work;
                lock (Sync)
                {
                    if (Queue.First == null)
                        return;
                    work = Queue.First.Value;
                    Queue.RemoveFirst();
                }

                try
                {
                    work.Result = work.Callback();
                }
                catch (Exception ex)
                {
                    work.Error = ex;
                }
                finally
                {
                    lock (Sync)
                    {
                        work.Done = true;
                        Monitor.PulseAll(Sync);
                    }
                }
            }
        }
    }
}
