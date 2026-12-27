using System;
using System.Collections.Generic;
using System.Management;

namespace EmberRGB
{
    internal static class AsusNotebookFirmwareSource
    {
        internal static IList<SensorReading> Read(string board)
        {
            var rows = new List<SensorReading>();
            if (!AsusNotebookTelemetry.Supports(board))
                return rows;
            try
            {
                var options = new EnumerationOptions
                {
                    ReturnImmediately = true,
                    Timeout = TimeSpan.FromMilliseconds(300),
                };
                using (
                    var search = new ManagementObjectSearcher(
                        @"root\wmi",
                        "SELECT * FROM AsusAtkWmi_WMNB WHERE Active=TRUE",
                        options
                    )
                )
                using (var found = search.Get())
                {
                    ManagementObject firmware = null;
                    try
                    {
                        foreach (ManagementObject candidate in found)
                        {
                            var instance = candidate["InstanceName"] as string;
                            if (
                                instance == null
                                || !instance.StartsWith(@"ACPI\PNP0C14\", StringComparison.OrdinalIgnoreCase)
                            )
                            {
                                candidate.Dispose();
                                continue;
                            }
                            if (firmware != null)
                            {
                                candidate.Dispose();
                                return rows;
                            }
                            firmware = candidate;
                        }
                        if (firmware == null)
                            return rows;
                        foreach (
                            var endpoint in new[]
                            {
                                AsusNotebookTelemetry.Endpoint.CpuFan,
                                AsusNotebookTelemetry.Endpoint.GpuFan,
                                AsusNotebookTelemetry.Endpoint.CpuTemperature,
                            }
                        )
                        {
                            using (var args = firmware.GetMethodParameters("DSTS"))
                            {
                                args["Device_ID"] = (uint)endpoint;
                                using (
                                    var response = firmware.InvokeMethod(
                                        "DSTS",
                                        args,
                                        new InvokeMethodOptions { Timeout = TimeSpan.FromMilliseconds(300) }
                                    )
                                )
                                {
                                    if (
                                        response == null
                                        || !(response["ReturnValue"] is bool)
                                        || !(bool)response["ReturnValue"]
                                        || !(response["device_status"] is uint)
                                    )
                                        continue;
                                    var reading = AsusNotebookTelemetry.Map(
                                        board,
                                        endpoint,
                                        (uint)response["device_status"]
                                    );
                                    if (reading != null)
                                        rows.Add(reading);
                                }
                            }
                        }
                    }
                    finally
                    {
                        if (firmware != null)
                            firmware.Dispose();
                    }
                }
            }
            catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Runtime.InteropServices.COMException) { }
            return rows;
        }
    }
}
