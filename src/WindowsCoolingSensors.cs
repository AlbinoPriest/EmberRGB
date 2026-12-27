using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;

namespace EmberRGB
{
    internal sealed class WindowsCoolingSensors
    {
        internal const string Source = "Windows firmware sensors";
        const int Limit = 64;
        static readonly SensorReading[] Empty = new SensorReading[0];
        Task<SensorReading[]> pending;
        SensorReading[] readings = Empty;
        double startedAt,
            nextRead,
            validUntil;

        internal IList<SensorReading> Read(double now)
        {
            if (pending != null && pending.IsCompleted)
            {
                readings =
                    pending.Status == TaskStatus.RanToCompletion && now - startedAt <= 6
                        ? pending.Result
                        : Empty;
                // Observe faults so the same hardware failure does not leak to the scheduler.
                if (pending.IsFaulted)
                    System.Diagnostics.Trace.WriteLine(pending.Exception);
                pending = null;
                validUntil = startedAt + 6;
                nextRead = now + (readings.Length == 0 ? 60 : 2);
            }
            if (pending == null && now >= nextRead)
            {
                startedAt = now;
                pending = Task.Run((Func<SensorReading[]>)Query);
            }
            return now <= validUntil ? readings : Empty;
        }

        static SensorReading[] Query()
        {
            var rows = new List<SensorReading>();
            Add(
                rows,
                @"root\wmi",
                "SELECT InstanceName,CurrentTemperature,Active FROM MSAcpi_ThermalZoneTemperature",
                row =>
                    MapTemperature(
                        row["InstanceName"] as string,
                        row["CurrentTemperature"] as uint?,
                        row["Active"] as bool?
                    )
            );
            Add(
                rows,
                @"root\cimv2",
                "SELECT DeviceID,Name,CurrentReading FROM CIM_Tachometer",
                row =>
                    MapTachometer(
                        row["DeviceID"] as string,
                        row["Name"] as string,
                        row["CurrentReading"] as int?
                    )
            );
            return rows.GroupBy(row => row.Key, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() == 1)
                .Select(group => group.First())
                .ToArray();
        }

        static void Add(
            List<SensorReading> rows,
            string scope,
            string query,
            Func<ManagementObject, SensorReading> map
        )
        {
            try
            {
                var options = new EnumerationOptions
                {
                    ReturnImmediately = true,
                    Timeout = TimeSpan.FromMilliseconds(400),
                };
                using (var search = new ManagementObjectSearcher(scope, query, options))
                using (var found = search.Get())
                {
                    int scanned = 0;
                    foreach (ManagementObject item in found)
                        using (item)
                        {
                            if (++scanned > Limit)
                                break;
                            var row = map(item);
                            if (row != null)
                                rows.Add(row);
                        }
                }
            }
            catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Runtime.InteropServices.COMException) { }
        }

        internal static SensorReading MapTemperature(string instance, uint? tenthsKelvin, bool? active)
        {
            // ACPI's current temperature is tenths of a kelvin. The firmware zone is
            // not necessarily a board temperature, CPU die or coolant sensor.
            if (!ValidIdentity(instance) || !tenthsKelvin.HasValue || active != true)
                return null;
            double celsius = tenthsKelvin.Value / 10.0 - 273.15;
            if (celsius < -40 || celsius > 150)
                return null;
            return new SensorReading
            {
                Key = Source + ":acpi:" + instance,
                Device = instance,
                Sensor = instance,
                Provider = Source,
                Label = "ACPI thermal zone",
                Unit = "°C",
                Value = celsius,
                Metric = SensorMetric.Unknown,
            };
        }

        internal static SensorReading MapTachometer(string instance, string name, int? rpm)
        {
            // CIM_Tachometer.CurrentReading is measured RPM. Win32_Fan.DesiredSpeed
            // is a request and cannot be substituted for measured telemetry.
            if (!ValidIdentity(instance) || !rpm.HasValue || rpm.Value < 0 || rpm.Value > 50000)
                return null;
            return new SensorReading
            {
                Key = Source + ":tachometer:" + instance,
                Device = instance,
                Sensor = instance,
                Provider = Source,
                Label = ValidIdentity(name) ? name : "Firmware tachometer",
                Unit = "RPM",
                Value = rpm.Value,
                Metric = SensorMetric.Fan,
            };
        }

        static bool ValidIdentity(string instance)
        {
            return !String.IsNullOrWhiteSpace(instance)
                && instance.Length <= 256
                && !instance.Any(Char.IsControl);
        }
    }
}
