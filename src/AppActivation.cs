using System;
using System.Threading;

namespace EmberRGB
{
    public sealed class AppActivation : IDisposable
    {
        const string DefaultName = @"Local\EmberRGB.Show";
        readonly string endpoint;
        readonly EventWaitHandle signal;
        readonly RegisteredWaitHandle listener;
        int disposed;

        public AppActivation(Action show, string name = DefaultName)
        {
            endpoint = name;
            signal = new EventWaitHandle(false, EventResetMode.AutoReset, name);
            // Keep user code outside the registered wait. A synchronous callback may
            // itself close the app or wait for the UI thread that is disposing it.
            WaitCallback activate = state =>
            {
                if (Volatile.Read(ref disposed) == 0)
                    show();
            };
            listener = ThreadPool.RegisterWaitForSingleObject(
                signal,
                (state, timedOut) => ThreadPool.QueueUserWorkItem(activate),
                null,
                Timeout.Infinite,
                false
            );
        }

        public static bool RequestShow(string name = DefaultName, int timeout = 1000)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                try
                {
                    using (var handle = EventWaitHandle.OpenExisting(name))
                    {
                        handle.Set();
                        return true;
                    }
                }
                catch (WaitHandleCannotBeOpenedException) { }
                if (watch.ElapsedMilliseconds >= timeout)
                    return false;
                Thread.Sleep(25);
            } while (true);
        }

        bool EndpointClosed()
        {
            EventWaitHandle remaining;
            if (!EventWaitHandle.TryOpenExisting(endpoint, out remaining))
                return true;
            remaining.Dispose();
            return false;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
                return;
            var drained = new ManualResetEvent(false);
            if (!listener.Unregister(drained) || drained.WaitOne(250))
            {
                signal.Dispose();
                drained.Dispose();
                // A wait implementation may signal completion just before dropping its
                // last kernel reference. Do not advertise a closing endpoint to a relaunch.
                // A different process can also hold it open, so never wait indefinitely.
                SpinWait.SpinUntil(EndpointClosed, 100);
                return;
            }
            // Under thread-pool starvation, finish cleanup once the wait releases
            // its reference to the named event, without keeping the UI blocked.
            ThreadPool.RegisterWaitForSingleObject(
                drained,
                (state, timedOut) =>
                {
                    signal.Dispose();
                    drained.Dispose();
                },
                null,
                Timeout.Infinite,
                true
            );
        }
    }
}
