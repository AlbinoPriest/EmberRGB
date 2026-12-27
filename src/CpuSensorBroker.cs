using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace EmberRGB
{
    internal static class CpuSensorBroker
    {
        internal const string Name = "EmberRGB.CpuSensors.v1";

        // Older helpers automatically contact ASUS COM on v2. Never probe that
        // endpoint for a direct-only request, even if the new one is offline.
        internal const string BoardPipe = "EmberRGB.BoardSensors.v3";
        internal const string LegacyBoardPipe = "EmberRGB.BoardSensors.v2";
        internal const string Service = "EmberRGBCpuSensors";
        const int MaxFrame = 16384;
        const int MaxRows = 192;
        static readonly SecurityIdentifier SystemAccount = new SecurityIdentifier(
            WellKnownSidType.LocalSystemSid,
            null
        );

        internal static PipeSecurity ServerSecurity()
        {
            var acl = new PipeSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.SetOwner(SystemAccount);
            acl.AddAccessRule(
                new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                    PipeAccessRights.FullControl,
                    AccessControlType.Deny
                )
            );
            acl.AddAccessRule(
                new PipeAccessRule(SystemAccount, PipeAccessRights.FullControl, AccessControlType.Allow)
            );
            acl.AddAccessRule(
                new PipeAccessRule(
                    new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                    PipeAccessRights.Read | PipeAccessRights.ReadPermissions | PipeAccessRights.Synchronize,
                    AccessControlType.Allow
                )
            );
            return acl;
        }

        internal static byte[] Encode(IList<SensorReading> rows, DateTime sampledAt)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                if (rows.Count > MaxRows)
                    throw new IOException("Too many CPU sensor readings.");
                writer.Write(sampledAt.Ticks);
                writer.Write(rows.Count);
                foreach (var row in rows)
                {
                    writer.Write(row.Key);
                    writer.Write(row.Sensor);
                    writer.Write(row.Label);
                    writer.Write(row.Unit);
                    writer.Write((int)row.Metric);
                    writer.Write(row.Value);
                }
                if (stream.Length > MaxFrame)
                    throw new IOException("CPU sensor response exceeds its limit.");
                return stream.ToArray();
            }
        }

        internal static List<SensorReading> Decode(
            byte[] frame,
            string model,
            int packages,
            DateTime now,
            string board = null
        )
        {
            var rows = new List<SensorReading>();
            if (frame == null || frame.Length > MaxFrame || frame.Length < 12)
                return rows;
            using (var stream = new MemoryStream(frame, false))
            using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                long timestamp = reader.ReadInt64();
                if (timestamp < now.AddSeconds(-3).Ticks || timestamp > now.Ticks)
                    return rows;
                int count = reader.ReadInt32();
                if (count < 0 || count > MaxRows)
                    return rows;
                var keys = new HashSet<string>(StringComparer.Ordinal);
                string package = LibreCpuSource.PackagePath(model, packages);
                for (int i = 0; i < count; i++)
                {
                    var row = new SensorReading
                    {
                        Key = reader.ReadString(),
                        Sensor = reader.ReadString(),
                        Label = reader.ReadString(),
                        Unit = reader.ReadString(),
                        Metric = (SensorMetric)reader.ReadInt32(),
                        Value = reader.ReadDouble(),
                        Provider = LibreHardwareSensorMapper.Provider,
                        Device = package,
                    };
                    if (board != null)
                    {
                        if (!keys.Add(row.Key))
                            return new List<SensorReading>();
                        if (LibreBoardTelemetry.Validate(row, board))
                        {
                            row.Device = board;
                        }
                        else if (AsusNotebookTelemetry.Validate(row, board))
                        {
                            row.Provider = AsusNotebookTelemetry.Source;
                            row.Device = board;
                        }
                        else if (AsusBoardTelemetry.Validate(row, board))
                        {
                            row.Provider = AsusBoardTelemetry.Provider;
                            row.Device = AsusBoardTelemetry.Board;
                        }
                        else
                            return new List<SensorReading>();
                        rows.Add(row);
                        continue;
                    }
                    const string cpuPrefix = "CPU [#0]: ";
                    string reported = row.Sensor.StartsWith(cpuPrefix, StringComparison.Ordinal)
                        ? row.Sensor.Substring(cpuPrefix.Length)
                        : row.Sensor;
                    if (
                        package == null
                        || !LibreCpuSource.Matches(model, reported, packages)
                        || !row.Key.StartsWith(
                            LibreHardwareSensorMapper.Provider + ":" + package + "/",
                            StringComparison.Ordinal
                        )
                        || !keys.Add(row.Key)
                        || !row.HasValidValue
                        || String.IsNullOrWhiteSpace(row.Label)
                        || !ValidMetric(row)
                    )
                        return new List<SensorReading>();
                    rows.Add(row);
                }
                return stream.Position == stream.Length ? rows : new List<SensorReading>();
            }
        }

        static bool ValidMetric(SensorReading row)
        {
            switch (row.Metric)
            {
                case SensorMetric.Unknown:
                    return true;
                case SensorMetric.CpuTemperature:
                    return row.Unit == "°C" && row.Value >= 0 && row.Value <= 150;
                case SensorMetric.CpuPower:
                    return row.Unit == "W" && row.Value > 0;
                case SensorMetric.CoreClock:
                case SensorMetric.PerformanceCoreClock:
                case SensorMetric.EfficiencyCoreClock:
                    return row.Unit == "MHz" && row.Value > 0 && row.Value <= 10000;
                default:
                    return false;
            }
        }

        internal static List<SensorReading> TryRead(string model, int packages)
        {
            return Read(Name, model, packages, null);
        }

        internal static List<SensorReading> TryReadBoard(string board, bool allowLegacy = false)
        {
            return SelectBoardPipe(board, allowLegacy, name => Read(name, null, 0, board));
        }

        internal static List<SensorReading> SelectBoardPipe(
            string board,
            bool allowLegacy,
            Func<string, List<SensorReading>> read
        )
        {
            if (allowLegacy && AsusBoardTelemetry.Supports(board))
            {
                var compatible = read(LegacyBoardPipe);
                if (compatible.Count != 0)
                    return compatible;
                return read(AsusBoardTelemetry.PipeName);
            }
            var direct = read(BoardPipe);
            direct.RemoveAll(row => row.Provider == AsusBoardTelemetry.Provider);
            return direct;
        }

        static List<SensorReading> Read(string pipeName, string model, int packages, string board)
        {
            try
            {
                using (
                    var pipe = new NamedPipeClientStream(
                        ".",
                        pipeName,
                        PipeDirection.In,
                        PipeOptions.Asynchronous,
                        TokenImpersonationLevel.Identification
                    )
                )
                {
                    pipe.Connect(35);
                    if (!SystemAccount.Equals(pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier))))
                        return new List<SensorReading>();
                    var clock = Stopwatch.StartNew();
                    using (var stream = new MemoryStream())
                    {
                        var buffer = new byte[4096];
                        while (true)
                        {
                            int idle = 650 - (int)clock.ElapsedMilliseconds;
                            if (idle < 1)
                                return new List<SensorReading>();
                            var pending = pipe.ReadAsync(buffer, 0, buffer.Length);
                            if (!pending.Wait(idle))
                                return new List<SensorReading>();
                            int n = pending.Result;
                            if (n == 0)
                                break;
                            if (stream.Length + n > MaxFrame)
                                return new List<SensorReading>();
                            stream.Write(buffer, 0, n);
                        }
                        return Decode(stream.ToArray(), model, packages, DateTime.UtcNow, board);
                    }
                }
            }
            catch (IOException) { }
            catch (TimeoutException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (AggregateException) { }
            catch (System.Security.SecurityException) { }
            return new List<SensorReading>();
        }
    }
}
