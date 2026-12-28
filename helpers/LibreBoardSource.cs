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
            manufacturer;
        object[] ecSources;
        byte waterBank;
        bool initialized,
            ecRestoreFailed;
        readonly Stopwatch clock = Stopwatch.StartNew();
        long nextFanProbe;
        bool monitorRestoreFailed;
        int failedFanProbes;
        Dictionary<int, string> fanLabels;
        ushort[] fanCounters;
        string mappedChip;
        int mappedPort;
        readonly bool desktop;
        // Only a local administrator can opt in, once per service installation.
        readonly bool allowScopedAccess = object.Equals(
            Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\EmberRGBCpuSensors",
                "ScopedMonitorAccess", 0), 1);
        readonly string board;
        readonly string vendor;
        readonly Action<string> diagnostic;

        internal LibreBoardSource(string board, string vendor, Action<string> diagnostic = null, bool desktop = false)
        {
            this.board = board;
            this.desktop = desktop;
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
                if (model == null)
                    return rows;
                if ((desktop || (allowScopedAccess && model.ToString() == "ROG_MAXIMUS_Z690_HERO"))
                    && !monitorRestoreFailed && clock.ElapsedMilliseconds >= nextFanProbe)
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
                        nextFanProbe = clock.ElapsedMilliseconds + (failedFanProbes++ < 2 ? 1500 : 30000);
                    else
                        failedFanProbes = 0;
                }
                try
                {
                    if (ecSources != null && ecSources.Length > 0 && !ecRestoreFailed)
                        WithMutex("Access_EC", () => ReadEcSources(rows));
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
            return e is NullReferenceException
                || e is IOException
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
                    ecSources = sources
                        .Cast<object>()
                        .Where(IsSupportedDescriptor)
                        .GroupBy(source => (string)Get(source, "Name"))
                        .Where(group => group.Count() == 1)
                        .Select(group => group.First())
                        .ToArray();
                    var inlet = ecSources.FirstOrDefault(source => (string)Get(source, "Name") == "Water In");
                    // Do not add bank switches on systems that previously only
                    // exposed sensors outside the selected bank.
                    if (inlet != null)
                        waterBank = (byte)((ushort)Get(inlet, "Register") >> 8);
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
                    ushort address = DiscoverMonitor(port, slot, channels);
                    if (address == 0)
                        continue;
                    devices++;
                }
                finally
                {
                    Call(port, "Close");
                }
            }
            if (devices == 1 && !monitorRestoreFailed)
                rows.AddRange(channels);
        }

        ushort DiscoverMonitor(object port, ushort slot, List<SensorReading> channels)
        {
            ushort id;
            ushort address = Probe(port, slot, channels, false, out id);
            if (address != 0 || !desktop || slot != 0x2e || (id != 0xffff && id != 0
                && (id >> 8) != 0x86 && (id >> 8) != 0x87))
                return address;
            // Do not enter IT87 mode on secondary ports. Some leave it latched.
            return Probe(port, slot, channels, true, out id);
        }

        ushort Probe(object port, ushort slot, List<SensorReading> channels, bool ite, out ushort identity)
        {
            Call(port, ite ? "IT87Enter" : "WinbondNuvotonFintekEnter");
            try
            {
                identity = (ushort)Call(port, "ReadWord", (byte)0x20);
                Report("Configuration port " + slot.ToString("X") + " chip ID " + identity.ToString("X4"));
                string chip = BoardFanChip.Identify(identity, model.ToString());
                if (chip == null || (chip[0] == 'I') != ite
                    || identity != (ushort)Call(port, "ReadWord", (byte)0x20))
                    return 0;
                bool fintek = chip[0] == 'F';
                if (fintek && (ushort)Call(port, "ReadWord", (byte)0x23) != 0x1934)
                    return 0;
                byte previous = (byte)Call(port, "ReadByte", (byte)0x07);
                try
                {
                    // PawnIO FindBars changes the selected logical device.
                    Call(port, "FindBars");
                    byte logical = (byte)(chip[0] == 'N' ? 11 : chip == "F71858" ? 2 : 4);
                    Call(port, "Select", logical);
                    if ((byte)Call(port, "ReadByte", (byte)0x07) != logical)
                        return 0;
                    ushort raw = (ushort)Call(port, "ReadWord", (byte)0x60);
                    ushort address = fintek && (raw & 7) == 5 ? (ushort)(raw & 0xfff8) : raw;
                    Report("Monitor address " + address.ToString("X4"));
                    if (
                        address >= 0x100
                        && (address & 0xf007) == 0
                        && raw == (ushort)Call(port, "ReadWord", (byte)0x60)
                    )
                    {
                        int location = (slot << 16) | address;
                        if (mappedChip != chip || mappedPort != location)
                        {
                            fanLabels = null;
                            fanCounters = null;
                            mappedChip = chip;
                            mappedPort = location;
                        }
                        if (ite || fintek)
                        {
                            ReadFlat(port, address, channels);
                            return address;
                        }
                        if (chip == "NCT6779D")
                        {
                            ReadNuvoton(port, address, channels);
                            return address;
                        }
                        Func<byte> access = () => (byte)Call(port, "ReadByte", (byte)0x28);
                        bool approved = allowScopedAccess && chip == "NCT6798D" && slot == 0x2e && address == 0x290
                            && model.ToString() == "ROG_MAXIMUS_Z690_HERO"
                            && String.Equals(vendor, "ASUSTeK COMPUTER INC.", StringComparison.OrdinalIgnoreCase);
                        bool sampled = LibreBoardTelemetry.WithMonitorAccess(
                            approved, access, value => Call(port, "WriteByte", (byte)0x28, value),
                            () => ReadNuvoton(port, address, channels),
                            () => monitorRestoreFailed = true);
                        if (!sampled)
                            Report("Monitor locked or access verification failed.");
                        return address;
                    }
                    return 0;
                }
                finally
                {
                    Call(port, "Select", previous);
                }
            }
            finally
            {
                Call(port, ite ? "IT87Exit" : "WinbondNuvotonFintekExit");
            }
        }

        bool TryMapFans(object port, ushort address)
        {
            object chip = Enum.Parse(Type(Lpc + "Chip"), mappedChip);
            object device;
            ushort[] counters = null;
            if (mappedChip[0] == 'N')
            {
                device = Activator.CreateInstance(Type(Lpc + "Nct677X"), port, chip,
                    (byte)Call(port, "ReadByte", (byte)0x21), address);
                counters = (ushort[])device.GetType().GetField("_fanCountRegister",
                    Hidden | BindingFlags.Instance).GetValue(device);
                if (counters == null || counters.Length == 0)
                    return false;
            }
            else if (mappedChip[0] == 'F')
                device = Activator.CreateInstance(Type(Lpc + "F718XX"), port, chip, address);
            else
                device = Activator.CreateInstance(Type(Lpc + "IT87XX"), port, chip, address,
                    (ushort)0, (byte)((byte)Call(port, "ReadByte", (byte)0x22) & 15), null, null);
            int count = ((Array)Get(device, "Fans")).Length;
            if (count < 1 || count > 7 || (counters != null && count > counters.Length))
                return false;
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
            var labels = new Dictionary<int, string>();
            var fans = args[6] as IEnumerable;
            if (fans == null)
                return false;
            foreach (object fan in fans)
            {
                if (fan == null)
                    return false;
                int channel = (int)fan.GetType().GetField("Index").GetValue(fan);
                string label = (string)fan.GetType().GetField("Name").GetValue(fan);
                if (channel < 0 || channel >= count || labels.ContainsKey(channel))
                    return false;
                labels.Add(channel, label);
            }
            // Unknown board layouts cannot identify a CPU header by channel order.
            if (model.ToString() == "Unknown" || manufacturer.ToString() == "Unknown" || labels.Count == 0)
            {
                labels.Clear();
                for (int i = 0; i < count; i++)
                    labels.Add(i, "Fan " + (i + 1).ToString(CultureInfo.InvariantCulture));
            }
            // Keep only board metadata, never a port, chip instance or sample.
            fanCounters = counters;
            fanLabels = labels;
            return true;
        }

        // F718xx and 16-bit IT87 have flat tachometer registers. Do not call
        // Update, SetControl, GPIO hooks or force bank zero on banked devices.
        void ReadFlat(object port, ushort address, List<SensorReading> channels)
        {
            bool ite = mappedChip[0] == 'I';
            ushort index = (ushort)(address + 5), data = (ushort)(address + 6);
            Func<byte, byte> read = reg =>
            {
                Call(port, "WriteIoPort", index, reg);
                byte value = (byte)Call(port, "ReadIoPort", data);
                if (ite && mappedChip != "IT8688E" && (byte)Call(port, "ReadIoPort", index) != reg)
                    throw new IOException("ITE register selection changed.");
                return value;
            };
            Func<bool> valid = () =>
            {
                if (!ite)
                    return (ushort)Call(port, "ReadWord", (byte)0x23) == 0x1934;
                byte vendorId = read(0x58);
                return (vendorId == 0x90 || vendorId == 0x7f) && (read(0) & 16) != 0
                    && (mappedChip != "IT8689E" || (read(6) & 0x60) == 0);
            };
            if (!valid() || (fanLabels == null && !TryMapFans(port, address)))
                return;
            int modes = ite ? read(0x0c) : 0;
            var samples = new List<SensorReading>();
            foreach (var header in fanLabels)
            {
                double? rpm = BoardFanChip.ReadCounter(mappedChip, header.Key, modes, read);
                if (!rpm.HasValue)
                    continue;
                var row = LibreBoardTelemetry.Map(board, BoardFanChip.Channel(mappedChip, header.Key),
                    header.Value, rpm.Value, false);
                if (row != null)
                    samples.Add(row);
            }
            if (valid() && (!ite || modes == read(0x0c)))
                channels.AddRange(samples);
        }

        void ReadNuvoton(object port, ushort address, List<SensorReading> rows)
        {
            ushort index = (ushort)(address + 5),
                data = (ushort)(address + 6);
            Action<ushort, byte> write = (target, value) => Call(port, "WriteIoPort", target, value);
            Func<ushort, byte> read = target => (byte)Call(port, "ReadIoPort", target);
            write(index, 0x4e);
            byte bank = read(data);
            if (bank == 0xff)
                return;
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
                if (fanLabels == null && !TryMapFans(port, address))
                    return;
                foreach (var header in fanLabels)
                {
                    int channel = header.Key;
                    string label = header.Value;
                    ushort counter = fanCounters[channel];
                    byte high = register(counter),
                        low = register((ushort)(counter + 1));
                    if (high != register(counter))
                        continue;
                    double? rpm = LibreBoardTelemetry.FanRpm(high, low);
                    if (rpm.HasValue)
                    {
                        var row = LibreBoardTelemetry.Map(
                            board,
                            BoardFanChip.Channel(mappedChip, channel),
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

        static bool IsSupportedDescriptor(object source)
        {
            string type = Get(source, "Type").ToString();
            byte size = (byte)Get(source, "Size");
            bool thermal = type == "Temperature" && size == 1;
            return (thermal || (type == "Fan" && size == 2))
                && (byte)(ushort)Get(source, "Register") <= 0xff - size
                && LibreBoardTelemetry.EcChannel((string)Get(source, "Name"), thermal) != null;
        }

        // Read the default bank and the existing Water In bank in one transaction.
        // No new bank is selected merely to discover an additional sensor.
        void ReadEcSources(List<SensorReading> rows)
        {
            using (var io = (IDisposable)Activator.CreateInstance(Type(Ec + "WindowsEmbeddedControllerIO")))
            {
                var flags = Hidden | BindingFlags.Instance;
                var read = io.GetType().GetMethod("ReadByteOp", flags);
                var write = io.GetType().GetMethod("WriteByteOp", flags);
                const byte select = 0xff;
                byte before;
                if (!ReadEc(read, io, select, out before) || before != 0)
                    return;
                var samples = new List<SensorReading>();
                if (!ReadBank(read, io, before, samples))
                    return;
                if (waterBank != 0)
                {
                    byte current;
                    try
                    {
                        if (
                            !(bool)write.Invoke(io, new object[] { select, waterBank })
                            || !ReadEc(read, io, select, out current)
                            || current != waterBank
                            || !ReadBank(read, io, waterBank, samples)
                        )
                            return;
                    }
                    finally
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
                if (!ecRestoreFailed)
                    rows.AddRange(samples);
            }
        }

        bool ReadBank(MethodInfo read, object io, byte bank, List<SensorReading> samples)
        {
            foreach (var source in ecSources)
            {
                ushort register = (ushort)Get(source, "Register");
                if ((register >> 8) != bank)
                    continue;
                byte index = (byte)register;
                bool thermal = (byte)Get(source, "Size") == 1;
                byte first,
                    second = 0,
                    repeat;
                if (!ReadEc(read, io, index, out first))
                    continue;
                bool little = (bool)Get(source, "IsLittleEndian");
                if (
                    !thermal
                    && (
                        !ReadEc(read, io, (byte)(index + 1), out second)
                        || !ReadEc(read, io, little ? (byte)(index + 1) : index, out repeat)
                        || repeat != (little ? second : first)
                    )
                )
                    continue;
                var result = LibreBoardTelemetry.MapEc(
                    board,
                    (string)Get(source, "Name"),
                    thermal,
                    first,
                    second,
                    little,
                    (int)Get(source, "Blank"),
                    (float)Get(source, "Factor"),
                    (float)Get(source, "Offset")
                );
                if (result != null)
                    samples.Add(result);
            }
            byte current;
            return ReadEc(read, io, 0xff, out current) && current == bank;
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
