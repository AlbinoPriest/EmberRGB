using System;
using System.Threading;
using EmberRGB;

class ActivationTests
{
    static string UniqueName()
    {
        return @"Local\EmberRGB.ActivationTest." + Guid.NewGuid().ToString("N");
    }

    static void RepeatedActivation()
    {
        for (int i = 0; i < 40; i++)
        {
            string name = UniqueName();
            using (var notified = new ManualResetEvent(false))
            using (var activation = new AppActivation(() => notified.Set(), name))
            {
                for (int launch = 0; launch < 2; launch++)
                {
                    notified.Reset();
                    if (!AppActivation.RequestShow(name, 0) || !notified.WaitOne(2000))
                        throw new Exception("A second launch did not signal the existing instance.");
                }
            }
            if (AppActivation.RequestShow(name, 0))
                throw new Exception("Disposed activation endpoint remained available.");
        }
    }

    static void CallbackCanDispose()
    {
        string name = UniqueName();
        using (var returned = new ManualResetEvent(false))
        {
            AppActivation activation = null;
            activation = new AppActivation(
                () =>
                {
                    activation.Dispose();
                    returned.Set();
                },
                name
            );
            using (activation)
            {
                if (!AppActivation.RequestShow(name, 0) || !returned.WaitOne(2000))
                    throw new Exception("A callback could not dispose its own activation endpoint.");
                if (AppActivation.RequestShow(name, 0))
                    throw new Exception("Self-disposal left the endpoint open.");
            }
        }
    }

    static void CloseDuringCallback()
    {
        string name = UniqueName();
        using (var entered = new ManualResetEvent(false))
        using (var release = new ManualResetEvent(false))
        using (var finished = new ManualResetEvent(false))
        using (var closed = new ManualResetEvent(false))
        using (
            var activation = new AppActivation(
                () =>
                {
                    entered.Set();
                    release.WaitOne();
                    finished.Set();
                },
                name
            )
        )
        {
            if (!AppActivation.RequestShow(name, 0) || !entered.WaitOne(2000))
                throw new Exception("Callback did not start.");
            var closer = new Thread(() =>
            {
                activation.Dispose();
                closed.Set();
            })
            {
                IsBackground = true,
            };
            closer.Start();
            try
            {
                if (!closed.WaitOne(2000))
                    throw new Exception("Closing the endpoint waited for user code.");
                if (AppActivation.RequestShow(name, 0))
                    throw new Exception("A blocked callback kept the endpoint available.");
            }
            finally
            {
                release.Set();
                finished.WaitOne(2000);
                closer.Join(2000);
            }
        }
    }

    static int Main()
    {
        try
        {
            RepeatedActivation();
            CallbackCanDispose();
            CloseDuringCallback();
            Console.WriteLine(
                "PASS: repeated activation, endpoint cleanup, self-disposal and concurrent shutdown."
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
