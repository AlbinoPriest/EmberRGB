using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace EmberRGB
{
    // Adapts the pinned LHM 0.9.6 device identification, transports and board tables.
    // Never opens Computer.IsMotherboardEnabled or calls ISuperIO.Update/SetControl.
    internal sealed class LibreBoardSource
    {
        const string Hardware = "LibreHardwareMonitor.Hardware.";
        const string Board = Hardware + "Motherboard.";
        const string Lpc = Board + "Lpc.";
        const string Ec = Lpc + "EC.";
        const BindingFlags Hidden = BindingFlags.NonPublic;
        internal static readonly object LibraryAccess = new object();
        Assembly library;
        object model,
            manufacturer,
            waterIn;
        bool initialized,
            ecRestoreFailed;
        readonly Stopwatch clock = Stopwatch.StartNew();
        long nextFanProbe;
        readonly string board;
        readonly string vendor;
        readonly Action<string> diagnostic;

        internal LibreBoardSource(string board, string vendor, Action<string> diagnostic = null)
        {
            this.board = board;
            this.vendor = vendor;
            this.diagnostic = diagnostic;
        }

        internal List<SensorReading> Read()
        {
            var rows = new List<SensorReading>();
            lock (LibraryAccess)
            {
                try
                {
                    Initialize();
                }
                catch (Exception e)
                {
                    if (!Unavailable(e))
                        throw;
                    return rows;
                }
                if (model == null || model.ToString() == "Unknown")
                    return rows;
                if (clock.ElapsedMilliseconds >= nextFanProbe)
                {
                    try
                    {
                        WithMutex("Access_ISABUS.HTP.Method", () => ReadFans(rows));
                    }
                    catch (Exception e)
                    {
                        if (!Unavailable(e))
                            throw;
                        Report(e.GetBaseException().Message);
                    }
                    if (rows.Count == 0)
                        nextFanProbe = clock.ElapsedMilliseconds + 30000;
                }
                try
                {
                    if (waterIn != null && !ecRestoreFailed)
                        WithMutex("Access_EC", () => ReadWaterIn(rows));
                }
                catch (Exception e)
                {
                    if (!Unavailable(e))
                        throw;
                }
            }
            return rows;
        }

        static bool Unavailable(Exception e)
        {
            return e is IOException
                || e is UnauthorizedAccessException
                || e is TargetInvocationException
                || e is TypeLoadException
                || e is MissingMemberException
                || e is InvalidOperationException
                || e is ArgumentException
                || e is System.Security.SecurityException;
        }

        void Initialize()
        {
            if (initialized)
                return;
            library = Assembly.LoadFrom(
                Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "LibreHardwareMonitor",
                    "LibreHardwareMonitorLib.dll"
                )
            );
            var identification = Type(Board + "Identification");
            model = identification.GetMethod("GetModel").Invoke(null, new object[] { board });
            manufacturer = identification.GetMethod("GetManufacturer").Invoke(null, new object[] { vendor });
            if (model.ToString() != "Unknown" && manufacturer.ToString() == "ASUS")
            {
                var settings = Activator.CreateInstance(Type(Hardware + "Computer+Settings"), true);
                var ec = Type(Ec + "EmbeddedController");
                object controller = ec.GetMethod("Create", Hidden | BindingFlags.Static)
                    .Invoke(null, new[] { model, settings });
                if (controller != null && controller.GetType().FullName == Ec + "WindowsEmbeddedController")
                {
                    var sources = (IEnumerable)
                        ec.GetField("_sources", Hidden | BindingFlags.Instance).GetValue(controller);
                    var candidates = sources
                        .Cast<object>()
                        .Where(source =>
                            (string)Get(source, "Name") == "Water In"
                            && Get(source, "Type").ToString() == "Temperature"
                            && (byte)Get(source, "Size") == 1
                        )
                        .Take(2)
                        .ToArray();
                    if (candidates.Length == 1)
                        waterIn = candidates[0];
                }
            }
            initialized = true;
        }

        static void WithMutex(string name, Action read)
        {
            using (var mutex = new Mutex(false, @"Global\" + name))
            {
                bool acquired;
                try
                {
                    acquired = mutex.WaitOne(15);
                }
                catch (AbandonedMutexException)
                {
                    mutex.ReleaseMutex();
                    return;
                }
                if (!acquired)
                    return;
                try
                {
                    read();
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        void ReadFans(List<SensorReading> rows)
        {
            var channels = new List<SensorReading>();
            int devices = 0;
            foreach (ushort slot in new ushort[] { 0x2e, 0x4e })
            {
                object port = Activator.CreateInstance(Type(Lpc + "LpcPort"), slot, (ushort)(slot + 1));
                try
                {
                    ushort address = DiscoverNuvoton(port, slot);
                    if (address == 0)
                        continue;
                    devices++;
                    ReadNuvoton(port, address, channels);
                }
                finally
                {
                    Call(port, "Close");
                }
            }
            if (devices == 1)
                rows.AddRange(channels);
        }

        ushort DiscoverNuvoton(object port, ushort slot)
        {
            Call(port, "WinbondNuvotonFintekEnter");
            try
            {
                ushort identity = (ushort)Call(port, "ReadWord", (byte)0x20);
                Report("Configuration port " + slot.ToString("X") + " chip ID " + identity.ToString("X4"));
                if (identity != 0xd42b)
                    return 0;
                byte previous = (byte)Call(port, "ReadByte", (byte)0x07);
                try
                {
                    Call(port, "Select", (byte)0x0b);
                    byte access = (byte)Call(port, "ReadByte", (byte)0x28);
                    if ((access & 0x10) != 0)
                    {
                        Report("Nuvoton monitor I/O is locked; leaving register 0x28 unchanged.");
                        return 0;
                    }
                    Call(port, "FindBars");
                    ushort address = (ushort)Call(port, "ReadWord", (byte)0x60);
                    Report("Monitor address " + address.ToString("X4"));
                    if (
                        address >= 0x100
                        && (address & 0xf007) == 0
                        && address == (ushort)Call(port, "ReadWord", (byte)0x60)
                    )
                        return address;
                    return 0;
                }
                finally
                {
                    Call(port, "Select", previous);
                }
            }
            finally
            {
                Call(port, "WinbondNuvotonFintekExit");
            }
        }

        void ReadNuvoton(object port, ushort address, List<SensorReading> rows)
        {
            ushort index = (ushort)(address + 5),
                data = (ushort)(address + 6);
            Action<ushort, byte> write = (target, value) => Call(port, "WriteIoPort", target, value);
            Func<ushort, byte> read = target => (byte)Call(port, "ReadIoPort", target);
            write(index, 0x4e);
            byte bank = read(data);
            Func<ushort, byte> register = offset =>
            {
                write(index, 0x4e);
                write(data, (byte)(offset >> 8));
                write(index, (byte)offset);
                return read(data);
            };
            try
            {
                byte vendorHigh = register(0x804f),
                    vendorLow = register(0x004f);
                Report("Monitor vendor " + vendorHigh.ToString("X2") + vendorLow.ToString("X2"));
                if (vendorHigh != 0x5c || vendorLow != 0xa3)
                    return;
                object chip = Enum.Parse(Type(Lpc + "Chip"), "NCT6798D");
                object device = Activator.CreateInstance(
                    Type(Lpc + "Nct677X"),
                    port,
                    chip,
                    (byte)0x2b,
                    address
                );
                var configuration = Type(Board + "SuperIOHardware")
                    .GetMethod("GetBoardSpecificConfiguration", Hidden | BindingFlags.Static);
                var args = new object[]
                {
                    device,
                    manufacturer,
                    model,
                    0,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                };
                configuration.Invoke(null, args);
                var counters = (ushort[])
                    device
                        .GetType()
                        .GetField("_fanCountRegister", Hidden | BindingFlags.Instance)
                        .GetValue(device);
                foreach (object fan in (IEnumerable)args[6])
                {
                    int channel = (int)fan.GetType().GetField("Index").GetValue(fan);
                    string label = (string)fan.GetType().GetField("Name").GetValue(fan);
                    if (channel < 0 || channel >= counters.Length)
                        continue;
                    ushort counter = counters[channel];
                    byte high = register(counter),
                        low = register((ushort)(counter + 1));
                    if (high != register(counter))
                        continue;
                    double? rpm = LibreBoardTelemetry.FanRpm(high, low);
                    if (rpm.HasValue)
                    {
                        var row = LibreBoardTelemetry.Map(
                            board,
                            "nct6798d/fan/" + channel.ToString(CultureInfo.InvariantCulture),
                            label,
                            rpm.Value,
                            false
                        );
                        if (row != null)
                            rows.Add(row);
                    }
                }
                // A vanished or inaccessible chip must not turn bus high reads into stopped fans.
                if (register(0x804f) != 0x5c || register(0x004f) != 0xa3)
                    rows.Clear();
                Report("Mapped tachometers " + rows.Count);
            }
            finally
            {
                write(index, 0x4e);
                write(data, bank);
            }
        }

        void ReadWaterIn(List<SensorReading> rows)
        {
            ushort register = (ushort)Get(waterIn, "Register");
            byte bank = (byte)(register >> 8),
                index = (byte)register;
            if (index == 0xff)
                return;
            using (var io = (IDisposable)Activator.CreateInstance(Type(Ec + "WindowsEmbeddedControllerIO")))
            {
                var flags = Hidden | BindingFlags.Instance;
                var read = io.GetType().GetMethod("ReadByteOp", flags);
                var write = io.GetType().GetMethod("WriteByteOp", flags);
                const byte select = 0xff;
                byte before;
                if (!ReadEc(read, io, select, out before) || before != 0)
                    return;
                byte current,
                    value;
                bool selected = false;
                try
                {
                    selected = bank != before;
                    if (selected && !(bool)write.Invoke(io, new object[] { select, bank }))
                        return;
                    if (
                        !ReadEc(read, io, select, out current)
                        || current != bank
                        || !ReadEc(read, io, index, out value)
                        || !ReadEc(read, io, select, out current)
                        || current != bank
                    )
                        return;
                }
                finally
                {
                    if (selected)
                    {
                        ecRestoreFailed = true;
                        if (
                            (bool)write.Invoke(io, new object[] { select, before })
                            && ReadEc(read, io, select, out current)
                            && current == before
                        )
                            ecRestoreFailed = false;
                    }
                }
                if (ecRestoreFailed)
                    return;
                int temperature = unchecked((sbyte)value);
                if (temperature == (int)Get(waterIn, "Blank"))
                    return;
                var result = LibreBoardTelemetry.Map(
                    board,
                    "ec/water-in",
                    "Water In",
                    temperature * (float)Get(waterIn, "Factor") + (float)Get(waterIn, "Offset"),
                    true
                );
                if (result != null)
                    rows.Add(result);
            }
        }

        static bool ReadEc(MethodInfo read, object io, byte register, out byte value)
        {
            var args = new object[] { register, (byte)0 };
            bool success = (bool)read.Invoke(io, args);
            value = (byte)args[1];
            return success;
        }

        Type Type(string name)
        {
            return library.GetType(name, true);
        }

        void Report(string message)
        {
            if (diagnostic != null)
                diagnostic(message);
        }

        static object Get(object target, string name)
        {
            return target.GetType().GetProperty(name).GetValue(target, null);
        }

        static object Call(object target, string name, params object[] args)
        {
            return target.GetType().GetMethod(name).Invoke(target, args);
        }
    }
}
