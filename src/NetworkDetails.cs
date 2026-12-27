using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace EmberRGB
{
    public sealed class NetworkRate
    {
        public double Download,
            Upload;
    }

    public sealed class NetworkCollector : IDisposable
    {
        static readonly Guid Provider = new Guid("7dd42a49-5329-4832-8dfd-43d979153a88");
        static readonly ushort[] Events = { 10, 11, 26, 27, 42, 43, 58, 59 };

        [StructLayout(LayoutKind.Sequential)]
        struct Wnode
        {
            public uint Size,
                ProviderId;
            public ulong Context,
                Time;
            public Guid Guid;
            public uint ClientContext,
                Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Properties
        {
            public Wnode Wnode;
            public uint BufferSize,
                MinimumBuffers,
                MaximumBuffers,
                MaximumFileSize,
                LogFileMode,
                FlushTimer,
                EnableFlags,
                AgeLimit,
                NumberOfBuffers,
                FreeBuffers,
                EventsLost,
                BuffersWritten,
                LogBuffersLost,
                RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset,
                LoggerNameOffset;
        }

        [StructLayout(LayoutKind.Explicit, Size = 448)]
        struct Logfile
        {
            [FieldOffset(8)]
            public IntPtr LoggerName;

            [FieldOffset(28)]
            public uint Mode;

            [FieldOffset(424)]
            public EventCallback Callback;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate void EventCallback(IntPtr record);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern uint StartTrace(out ulong session, string name, IntPtr properties);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern uint ControlTrace(ulong session, string name, IntPtr properties, uint command);

        [DllImport("advapi32.dll")]
        static extern uint EnableTraceEx2(
            ulong session,
            ref Guid provider,
            uint control,
            byte level,
            ulong any,
            ulong all,
            uint timeout,
            IntPtr parameters
        );

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern ulong OpenTrace(ref Logfile logfile);

        [DllImport("advapi32.dll")]
        static extern uint ProcessTrace([In] ulong[] handles, uint count, IntPtr start, IntPtr end);

        [DllImport("advapi32.dll")]
        static extern uint CloseTrace(ulong trace);

        sealed class Count
        {
            public long Received,
                Sent;
        }

        readonly object countGate = new object();
        Dictionary<int, Count> counts = new Dictionary<int, Count>();
        readonly EventCallback callback;
        readonly string name = "EmberRGB.Network." + Guid.NewGuid().ToString("N");
        readonly Stopwatch interval = Stopwatch.StartNew();
        ulong session,
            trace = UInt64.MaxValue;
        IntPtr properties;
        Task consumer;
        long unknown;
        bool disposed;
        readonly Func<int, long, bool> acceptEvent;

        public NetworkCollector(Func<int, long, bool> acceptEvent = null)
        {
            this.acceptEvent = acceptEvent;
            if (IntPtr.Size != 8)
                throw new NotSupportedException("The network collector requires Windows x64.");
            ValidateSchema();
            callback = OnEvent;
            try
            {
                int size = Marshal.SizeOf(typeof(Properties));
                properties = Marshal.AllocHGlobal(size + (name.Length + 1) * 2);
                for (int i = 0; i < size + (name.Length + 1) * 2; i++)
                    Marshal.WriteByte(properties, i, 0);
                var p = new Properties
                {
                    Wnode = new Wnode
                    {
                        Size = (uint)(size + (name.Length + 1) * 2),
                        Flags = 0x20000,
                        ClientContext = 1,
                        Guid = Guid.NewGuid(),
                    },
                    BufferSize = 64,
                    MinimumBuffers = 2,
                    MaximumBuffers = 4,
                    LogFileMode = 0x100 | 0x10000000,
                    FlushTimer = 1,
                    LoggerNameOffset = (uint)size,
                };
                Marshal.StructureToPtr(p, properties, false);
                Marshal.Copy((name + '\0').ToCharArray(), 0, IntPtr.Add(properties, size), name.Length + 1);
                uint status = StartTrace(out session, name, properties);
                if (status != 0)
                    throw new Win32Exception(
                        (int)status,
                        "Windows could not start per-app network accounting."
                    );
                Guid provider = Provider;
                status = EnableTraceEx2(session, ref provider, 1, 5, UInt64.MaxValue, 0, 0, IntPtr.Zero);
                if (status != 0)
                    throw new Win32Exception((int)status);
                // Raw timestamps keep EVENT_HEADER.TimeStamp in the session QPC domain.
                IntPtr logger = Marshal.StringToHGlobalUni(name);
                try
                {
                    var log = new Logfile
                    {
                        LoggerName = logger,
                        Mode = 0x100 | 0x10000000 | 0x1000,
                        Callback = callback,
                    };
                    trace = OpenTrace(ref log);
                    if (trace == UInt64.MaxValue)
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                finally
                {
                    Marshal.FreeHGlobal(logger);
                }
                consumer = Task.Factory.StartNew(
                    () => ProcessTrace(new[] { trace }, 1, IntPtr.Zero, IntPtr.Zero),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default
                );
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static void ValidateSchema()
        {
            using (var metadata = new ProviderMetadata("Microsoft-Windows-Kernel-Network"))
            {
                foreach (ushort id in Events)
                {
                    var definition = metadata.Events.FirstOrDefault(e => e.Id == id && e.Version == 0);
                    if (definition == null)
                        throw new NotSupportedException("This Windows network event version is unsupported.");
                    var document = new XmlDocument { XmlResolver = null };
                    document.LoadXml(definition.Template);
                    var ns = new XmlNamespaceManager(document.NameTable);
                    ns.AddNamespace("e", "http://schemas.microsoft.com/win/2004/08/events");
                    var fields = document.SelectNodes("//e:data", ns);
                    if (
                        fields.Count < 2
                        || fields[0].Attributes["name"].Value != "PID"
                        || fields[1].Attributes["name"].Value != "size"
                        || fields[0].Attributes["inType"].Value != "win:UInt32"
                        || fields[1].Attributes["inType"].Value != "win:UInt32"
                    )
                        throw new NotSupportedException(
                            "Windows network event fields changed; accounting is unavailable."
                        );
                }
            }
        }

        public static bool Direction(ushort id, out bool upload)
        {
            upload = id == 10 || id == 26 || id == 42 || id == 58;
            return upload || id == 11 || id == 27 || id == 43 || id == 59;
        }

        void OnEvent(IntPtr record)
        {
            try
            {
                bool upload;
                ushort id = unchecked((ushort)Marshal.ReadInt16(record, 40));
                if (!Direction(id, out upload))
                    return;
                if (Marshal.ReadByte(record, 42) != 0 || unchecked((ushort)Marshal.ReadInt16(record, 86)) < 8)
                {
                    Interlocked.Increment(ref unknown);
                    return;
                }
                IntPtr payload = Marshal.ReadIntPtr(record, 96);
                int pid = Marshal.ReadInt32(payload);
                uint size = unchecked((uint)Marshal.ReadInt32(payload, 4));
                if (
                    pid <= 0
                    || size == 0
                    || (acceptEvent != null && !acceptEvent(pid, Marshal.ReadInt64(record, 16)))
                )
                    return;
                lock (countGate)
                {
                    Count value;
                    if (!counts.TryGetValue(pid, out value))
                    {
                        if (counts.Count >= 16384)
                        {
                            Interlocked.Increment(ref unknown);
                            return;
                        }
                        counts[pid] = value = new Count();
                    }
                    if (upload)
                        value.Sent += size;
                    else
                        value.Received += size;
                }
            }
            catch
            {
                Interlocked.Increment(ref unknown);
            }
        }

        public void WriteSample(BinaryWriter writer, int[] candidates, Func<int[], HashSet<int>> filter)
        {
            if (consumer != null && consumer.IsCompleted)
                throw new IOException("The Windows network consumer stopped unexpectedly.");
            double elapsed = interval.Elapsed.TotalSeconds;
            interval.Restart();
            long lost = Interlocked.Read(ref unknown);
            if (properties != IntPtr.Zero && ControlTrace(session, name, properties, 0) == 0)
            {
                var p = (Properties)Marshal.PtrToStructure(properties, typeof(Properties));
                lost += p.EventsLost + p.RealTimeBuffersLost;
            }
            Dictionary<int, Count> values;
            lock (countGate)
            {
                values = counts;
                counts = new Dictionary<int, Count>();
            }
            var allowed = filter == null ? null : filter(candidates);
            writer.Write(0x454E5431);
            writer.Write(elapsed);
            writer.Write(lost);
            writer.Write(allowed == null ? values.Count : allowed.Count);
            foreach (int pid in (IEnumerable<int>)allowed ?? values.Keys)
            {
                Count count;
                values.TryGetValue(pid, out count);
                writer.Write(pid);
                writer.Write(count == null ? 0L : count.Received);
                writer.Write(count == null ? 0L : count.Sent);
            }
            writer.Flush();
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            if (session != 0)
            {
                ControlTrace(session, name, properties, 1);
                session = 0;
            }
            if (trace != UInt64.MaxValue)
            {
                CloseTrace(trace);
                trace = UInt64.MaxValue;
            }
            if (consumer != null)
                try
                {
                    consumer.Wait(3000);
                }
                catch { }
            if (properties != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(properties);
                properties = IntPtr.Zero;
            }
            GC.KeepAlive(callback);
        }
    }

    public static class NetworkHelper
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeServerProcessId(
            Microsoft.Win32.SafeHandles.SafePipeHandle handle,
            out uint process
        );

        public static int Run(string[] args)
        {
            try
            {
                int parent;
                if (
                    args.Length != 2
                    || !NetworkRegistration.ValidPipe(args[0])
                    || !Int32.TryParse(args[1], out parent)
                )
                    return 2;
                using (var process = Process.GetProcessById(parent))
                {
                    if (process.SessionId != Process.GetCurrentProcess().SessionId)
                        return 2;
                }
                using (
                    var pipe = new NamedPipeClientStream(".", args[0], PipeDirection.InOut, PipeOptions.None)
                )
                {
                    pipe.Connect(10000);
                    uint server;
                    if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out server) || server != parent)
                        return 2;
                    return Serve(pipe, null);
                }
            }
            catch
            {
                return 1;
            }
        }

        internal static int Serve(
            PipeStream pipe,
            Func<int[], HashSet<int>> filter,
            Action clearFilter = null,
            Func<int, long, bool> acceptEvent = null
        )
        {
            NetworkCollector collector = null;
            try
            {
                using (var reader = new BinaryReader(pipe))
                using (var writer = new BinaryWriter(pipe))
                {
                    while (true)
                    {
                        int command;
                        try
                        {
                            command = reader.ReadInt32();
                        }
                        catch (EndOfStreamException)
                        {
                            break;
                        }
                        if (command == 0)
                            break;
                        if (command == 2)
                        {
                            if (clearFilter != null)
                                clearFilter();
                            if (collector != null)
                            {
                                collector.Dispose();
                                collector = null;
                            }
                            writer.Write(0x454E5431);
                            writer.Flush();
                            continue;
                        }
                        if (command != 3 && command != (filter == null ? 1 : 4))
                            return 2;
                        int[] candidates = null;
                        if (command == 4)
                        {
                            int size = reader.ReadInt32();
                            if (size < 0 || size > 16384)
                                return 2;
                            candidates = new int[size];
                            for (int i = 0; i < size; i++)
                                candidates[i] = reader.ReadInt32();
                        }
                        try
                        {
                            if (collector == null)
                                collector = new NetworkCollector(acceptEvent);
                            if (command == 3)
                            {
                                writer.Write(0x454E5431);
                                writer.Flush();
                            }
                            else
                                collector.WriteSample(writer, candidates, filter);
                        }
                        catch (Exception error)
                        {
                            writer.Write(0x454E5430);
                            string message = error.GetBaseException().Message;
                            writer.Write(message.Length > 512 ? message.Substring(0, 512) : message);
                            writer.Flush();
                            return 1;
                        }
                    }
                }
                return 0;
            }
            catch
            {
                return 1;
            }
            finally
            {
                if (collector != null)
                    collector.Dispose();
            }
        }
    }

    public sealed partial class ProcessNetworkClient : IDisposable
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeClientProcessId(
            Microsoft.Win32.SafeHandles.SafePipeHandle handle,
            out uint process
        );

        PipeStream pipe;
        Process helper;
        public bool AccountScoped { get; private set; }
        BinaryReader reader;
        BinaryWriter writer;
        readonly object gate = new object();
        bool active,
            warmed,
            disposed;
        long lastLost;
        public volatile bool Wanted,
            Ready;
        public string Status = "App network details are off";
        public bool Connected
        {
            get
            {
                var current = pipe;
                try
                {
                    return current != null && current.IsConnected && !disposed;
                }
                catch (ObjectDisposedException)
                {
                    return false;
                }
            }
        }

        Timer Deadline(int milliseconds)
        {
            var current = pipe;
            return new Timer(
                s =>
                {
                    try
                    {
                        if (current != null)
                            current.Dispose();
                    }
                    catch { }
                },
                null,
                milliseconds,
                Timeout.Infinite
            );
        }

        public async Task Start(bool automatic = false)
        {
            if (Connected)
                return;
            if (automatic && await Task.Run(() => NetworkRegistration.AccountBroker))
            {
                pipe = await Task.Run(() => NetworkRegistration.ConnectAccount());
                reader = new BinaryReader(pipe);
                writer = new BinaryWriter(pipe);
                AccountScoped = true;
                Status = "App traffic · current user TCP + UDP";
                return;
            }
            string name = "EmberRGB.Network." + Guid.NewGuid().ToString("N");
            var sid = WindowsIdentity.GetCurrent().User;
            var security = new PipeSecurity();
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(
                new PipeAccessRule(sid, PipeAccessRights.FullControl, AccessControlType.Allow)
            );
            security.AddAccessRule(
                new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                    PipeAccessRights.FullControl,
                    AccessControlType.Deny
                )
            );
            pipe = new NamedPipeServerStream(
                name,
                PipeDirection.InOut,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                65536,
                65536,
                security
            );
            try
            {
                var connected = ((NamedPipeServerStream)pipe).WaitForConnectionAsync();
                if (automatic)
                    await Task.Run(() => NetworkRegistration.Request(name, Process.GetCurrentProcess().Id));
                else
                    helper = await Task.Run(
                        () =>
                            Process.Start(
                                new ProcessStartInfo(
                                    Path.Combine(
                                        AppDomain.CurrentDomain.BaseDirectory,
                                        "EmberRGB.Network.exe"
                                    ),
                                    name + " " + Process.GetCurrentProcess().Id
                                )
                                {
                                    UseShellExecute = true,
                                    Verb = "runas",
                                    WindowStyle = ProcessWindowStyle.Hidden,
                                }
                            )
                    );
                if (await Task.WhenAny(connected, Task.Delay(12000)) != connected)
                    throw new IOException("The local network helper did not connect.");
                await connected;
                uint child;
                if (
                    !GetNamedPipeClientProcessId(pipe.SafePipeHandle, out child)
                    || (
                        automatic
                            ? !NetworkRegistration.TrustedHelper(child)
                            : helper == null || child != helper.Id
                    )
                )
                    throw new IOException("Network helper identity could not be verified.");
                reader = new BinaryReader(pipe);
                writer = new BinaryWriter(pipe);
                Status = "App network · TCP + UDP";
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void CheckResponse()
        {
            int magic = reader.ReadInt32();
            if (magic == 0x454E5430)
                throw new IOException(reader.ReadString());
            if (magic != 0x454E5431)
                throw new IOException("Invalid network helper response.");
        }

        void ExchangeState()
        {
            while (active != Wanted)
            {
                bool target = Wanted;
                writer.Write(target ? 3 : 2);
                writer.Flush();
                CheckResponse();
                active = target;
                Ready = false;
                warmed = false;
                lastLost = 0;
            }
        }

        public void SetActive(bool value)
        {
            if (Wanted != value)
                Ready = false;
            Wanted = value;
            if (!Connected)
                return;
            Task.Run(() =>
            {
                lock (gate)
                {
                    try
                    {
                        using (var deadline = Deadline(5000))
                            ExchangeState();
                    }
                    catch (Exception error)
                    {
                        Status = "App network collector unavailable · " + error.GetBaseException().Message;
                        Dispose();
                    }
                }
            });
        }

        public Dictionary<int, NetworkRate> Read(IEnumerable<int> candidates = null)
        {
            lock (gate)
            {
                if (!Connected || !Wanted)
                    return null;
                try
                {
                    using (var deadline = Deadline(5000))
                    {
                        ExchangeState();
                        if (!Wanted)
                            return null;
                        if (AccountScoped)
                        {
                            var ids = (candidates ?? Enumerable.Empty<int>())
                                .Where(id => id > 0)
                                .Distinct()
                                .Take(16384)
                                .ToArray();
                            writer.Write(4);
                            writer.Write(ids.Length);
                            foreach (int id in ids)
                                writer.Write(id);
                        }
                        else
                            writer.Write(1);
                        writer.Flush();
                        CheckResponse();
                        double seconds = reader.ReadDouble();
                        long lost = reader.ReadInt64();
                        int count = reader.ReadInt32();
                        if (
                            Double.IsNaN(seconds)
                            || Double.IsInfinity(seconds)
                            || seconds <= 0
                            || seconds > 600
                            || count < 0
                            || count > 16384
                        )
                            throw new IOException("Invalid network sample bounds.");
                        var result = new Dictionary<int, NetworkRate>();
                        for (int i = 0; i < count; i++)
                        {
                            int id = reader.ReadInt32();
                            long received = reader.ReadInt64(),
                                sent = reader.ReadInt64();
                            if (id <= 0 || received < 0 || sent < 0)
                                throw new IOException("Invalid network process totals.");
                            result[id] = new NetworkRate
                            {
                                Download = received / seconds,
                                Upload = sent / seconds,
                            };
                        }
                        bool known = warmed && lost == lastLost;
                        Ready = known;
                        lastLost = lost;
                        warmed = true;
                        Status = known
                            ? "App network · TCP + UDP"
                            : "App network warming up or recovering a lost sample";
                        return known ? result : null;
                    }
                }
                catch (Exception e)
                {
                    Status = "App network collector unavailable · " + e.GetBaseException().Message;
                    Dispose();
                    return null;
                }
            }
        }

        public void Dispose()
        {
            disposed = true;
            Wanted = false;
            Ready = false;
            var current = pipe;
            if (current != null)
                try
                {
                    current.Dispose();
                }
                catch { }
            lock (gate)
            {
                pipe = null;
                if (helper != null)
                {
                    helper.Dispose();
                    helper = null;
                }
                reader = null;
                writer = null;
            }
        }
    }
}
