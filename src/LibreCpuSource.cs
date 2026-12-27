using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace EmberRGB
{
    internal interface ICpuTemperatureSource : IDisposable
    {
        SensorReading Read(string expected, int packages);
    }

    internal sealed class LibreCpuSource : ICpuTemperatureSource
    {
        dynamic computer;
        Type hardwareInterface,
            sensorInterface;
        bool catalogMode,
            cpuEnabled;
        readonly bool cpuOnly;

        internal LibreCpuSource(bool cpuOnly = false)
        {
            this.cpuOnly = cpuOnly;
        }

        static readonly Dictionary<string, string> Units = new Dictionary<string, string>
        {
            { "Voltage", "V" },
            { "Current", "A" },
            { "Clock", "MHz" },
            { "Frequency", "Hz" },
            { "Temperature", "°C" },
            { "Load", "%" },
            { "Fan", "RPM" },
            { "Flow", "L/h" },
            { "Control", "%" },
            { "Level", "%" },
            { "Power", "W" },
            { "Data", "GiB" },
            { "SmallData", "MiB" },
            { "Throughput", "B/s" },
            { "TimeSpan", "s" },
            { "Energy", "mWh" },
            { "Noise", "dBA" },
            { "Conductivity", "µS/cm" },
            { "Humidity", "%" },
            { "Timing", "ns" },
            { "Factor", "" },
        };

        static string Normalize(string s)
        {
            return Regex
                .Replace((s ?? "").Replace("(R)", "").Replace("(TM)", ""), "[^A-Za-z0-9]", "")
                .ToUpperInvariant();
        }

        internal static string PackagePath(string model, int packages)
        {
            if (packages != 1 || String.IsNullOrWhiteSpace(model))
                return null;
            if (model.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0)
                return "/intelcpu/0";
            if (model.TrimStart().StartsWith("AMD ", StringComparison.OrdinalIgnoreCase))
                return "/amdcpu/0";
            return null;
        }

        internal static bool Matches(string expected, string found, int packages)
        {
            if (PackagePath(expected, packages) == null)
                return false;
            string a = Normalize(expected),
                b = Normalize(found);
            return a.Length >= 12 && a == b;
        }

        public SensorReading Read(string expected, int packages)
        {
            var matches = ReadSensors(expected, packages, false)
                .Where(r => r.Metric == SensorMetric.CpuTemperature)
                .Take(2)
                .ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        internal List<SensorReading> ReadSensors(
            string expected,
            int packages,
            bool catalog,
            bool includeCpu = true
        )
        {
            var found = new List<SensorReading>();
            string package = includeCpu ? PackagePath(expected, packages) : null;
            bool useCpu = package != null;
            if (!catalog && !useCpu)
                return found;
            try
            {
                if (computer != null && (catalogMode != catalog || cpuEnabled != useCpu))
                    Dispose();
                if (computer == null)
                {
                    string folder = Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        "LibreHardwareMonitor"
                    );
                    string file = Path.Combine(folder, "LibreHardwareMonitorLib.dll");
                    if (!File.Exists(file))
                        return found;
                    AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                    Assembly assembly = Assembly.LoadFrom(file);
                    hardwareInterface = assembly.GetType("LibreHardwareMonitor.Hardware.IHardware", true);
                    sensorInterface = assembly.GetType("LibreHardwareMonitor.Hardware.ISensor", true);
                    computer = Activator.CreateInstance(
                        assembly.GetType("LibreHardwareMonitor.Hardware.Computer", true)
                    );
                    computer.IsCpuEnabled = useCpu;
                    computer.IsNetworkEnabled = catalog && !cpuOnly;
                    computer.IsStorageEnabled = catalog && !cpuOnly;
                    computer.IsBatteryEnabled = catalog && !cpuOnly;
                    computer.Open();
                    catalogMode = catalog;
                    cpuEnabled = useCpu;
                }
                var hardware = ((System.Collections.IEnumerable)computer.Hardware).Cast<object>().ToArray();
                int cpuCount = hardware.Count(h => Kind(h) == "Cpu");
                foreach (var device in hardware)
                {
                    string kind = Kind(device);
                    string name = (string)Get(hardwareInterface, device, "Name");
                    if (
                        kind == "Cpu"
                        && (
                            cpuCount != 1
                            || !Matches(expected, name, packages)
                            || Get(hardwareInterface, device, "Identifier").ToString() != package
                        )
                    )
                        continue;
                    if (kind != "Cpu" && !catalog)
                        continue;
                    Collect(device, kind, name, catalog, found);
                }
                return found
                    .GroupBy(r => r.Key, StringComparer.Ordinal)
                    .Where(g => g.Count() == 1)
                    .Select(g => g.First())
                    .ToList();
            }
            catch (Exception e)
            {
                Dispose();
                throw new IOException("LibreHardwareMonitor readings unavailable.", e);
            }
        }

        string Kind(object hardware)
        {
            return Get(hardwareInterface, hardware, "HardwareType").ToString();
        }

        internal static bool IsMeasuredIntelClock(double reported, double timestampClock)
        {
            // v0.9.6 IntelCpu substitutes the TSC frequency, rounded to float, when a per-core MSR read fails.
            // A value indistinguishable from that fallback has no trustworthy measurement provenance.
            return reported > 0
                && timestampClock > 0
                && !Double.IsInfinity(reported)
                && !Double.IsInfinity(timestampClock)
                && (float)reported != (float)timestampClock;
        }

        void Collect(object device, string kind, string name, bool catalog, List<SensorReading> results)
        {
            var readable = new List<object>();
            foreach (
                object sensor in (System.Collections.IEnumerable)Get(hardwareInterface, device, "Sensors")
            )
            {
                string type = Get(sensorInterface, sensor, "SensorType").ToString();
                string label = (string)Get(sensorInterface, sensor, "Name");
                if (!catalog && type != "Temperature")
                    continue;
                var value = sensor.GetType().GetProperty("Value");
                if (
                    value == null
                    || value.PropertyType != typeof(float?)
                    || value.GetSetMethod() == null
                    || value.DeclaringType.FullName != "LibreHardwareMonitor.Hardware.Sensor"
                )
                    continue;
                // Reset only managed sample state. If Update skips the sensor, it stays null.
                sensorInterface.GetProperty("ValuesTimeWindow").SetValue(sensor, TimeSpan.Zero, null);
                value.SetValue(sensor, null, null);
                readable.Add(sensor);
            }
            try
            {
                hardwareInterface.GetMethod("Update").Invoke(device, null);
            }
            catch (TargetInvocationException)
            {
                return;
            }
            string deviceId = Get(hardwareInterface, device, "Identifier").ToString();
            double timestampClock = 0;
            if (deviceId.StartsWith("/intelcpu/", StringComparison.Ordinal) && catalog)
            {
                var frequency = device.GetType().GetProperty("TimeStampCounterFrequency");
                if (frequency != null && frequency.PropertyType == typeof(double))
                    timestampClock = (double)frequency.GetValue(device, null);
            }
            foreach (var sensor in readable)
            {
                object sample = Get(sensorInterface, sensor, "Value");
                if (sample == null)
                    continue;
                string type = Get(sensorInterface, sensor, "SensorType").ToString();
                string label = (string)Get(sensorInterface, sensor, "Name");
                string id = Get(sensorInterface, sensor, "Identifier").ToString();
                double value = Convert.ToDouble(sample);
                if (Double.IsNaN(value) || Double.IsInfinity(value))
                    continue;
                if (
                    kind == "Cpu"
                    && type == "Clock"
                    && deviceId == "/intelcpu/0"
                    && !IsMeasuredIntelClock(value, timestampClock)
                )
                    continue;
                if (
                    kind == "Cpu"
                    && type == "Temperature"
                    && (value < 0 || value > 150 || (deviceId == "/amdcpu/0" && value == 0))
                )
                    continue;
                // A package energy counter can report zero when it has not advanced.
                if (
                    kind == "Cpu"
                    && type == "Power"
                    && (label == "CPU Package" || label == "Package")
                    && value <= 0
                )
                    continue;
                var row = LibreHardwareSensorMapper.Map(
                    new LibreHardwareSensorRecord
                    {
                        HardwareType = kind,
                        HardwareIdentifier = deviceId,
                        HardwareName = name,
                        SensorType = type,
                        Identifier = id,
                        Name = label,
                        Value = value,
                    }
                );
                string unit;
                if (row == null && catalog && Units.TryGetValue(type, out unit))
                    row = new SensorReading
                    {
                        Key = LibreHardwareSensorMapper.Provider + ":" + id,
                        Device = deviceId,
                        Sensor = name,
                        Provider = LibreHardwareSensorMapper.Provider,
                        Label = label,
                        Unit = unit,
                        Value = value,
                    };
                if (row != null && row.HasValidValue)
                    results.Add(row);
            }
        }

        static object Get(Type type, object target, string name)
        {
            return type.GetProperty(name).GetValue(target, null);
        }

        static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            try
            {
                string name = new AssemblyName(args.Name).Name;
                if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return null;
                string path = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "LibreHardwareMonitor",
                    name + ".dll"
                );
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            try
            {
                if (computer != null)
                    computer.Close();
            }
            catch (Exception)
            { /* Treat provider cleanup failure as unavailable. */
            }
            finally
            {
                computer = null;
                AppDomain.CurrentDomain.AssemblyResolve -= Resolve;
            }
        }
    }
}
