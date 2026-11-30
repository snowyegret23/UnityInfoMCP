using System;
using System.Threading;
using UnityInfoBridge;

MainThreadDispatcher.Initialize();
int unityThread = Thread.CurrentThread.ManagedThreadId;
if ((int)MainThreadDispatcher.Invoke(() => unityThread, 100) != unityThread)
    throw new Exception("Direct Unity-thread invocation failed.");

int executed = 0;
Exception timeout = null;
var delayed = new Thread(() =>
{
    try { MainThreadDispatcher.Invoke(() => ++executed, 25); }
    catch (Exception ex) { timeout = ex; }
});
delayed.Start();
if (!delayed.Join(3000) || timeout is not TimeoutException || !timeout.Message.Contains("cancelled"))
    throw new Exception("A pending worker request did not finish with a cancellation.");
MainThreadDispatcher.Pump();
if (executed != 0)
    throw new Exception("A timed-out request still executed on the Unity thread.");

int value = 0;
Exception failure = null;
var worker = new Thread(() =>
{
    try { value = (int)MainThreadDispatcher.Invoke(() => Thread.CurrentThread.ManagedThreadId, 2000); }
    catch (Exception ex) { failure = ex; }
});
worker.Start();
while (!worker.Join(5))
    MainThreadDispatcher.Pump();
if (failure != null || value != unityThread)
    throw new Exception("Dispatch must execute on, and return results from, the Unity thread.", failure);
Console.WriteLine("Dispatcher regression tests passed.");
TypeCatalogTests.Run();
