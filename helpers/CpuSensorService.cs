using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Management;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;

namespace EmberRGB
{
    sealed class CpuSensorService : ServiceBase
    {
        readonly ManualResetEvent stopping = new ManualResetEvent(false);
        Thread worker,
            boardWorker;
        readonly bool boardTrial;

        CpuSensorService(bool boardTrial)
        {
            this.boardTrial = boardTrial;
            ServiceName = boardTrial ? "EmberRGBBoardTrial" : CpuSensorBroker.Service;
        }

        static void Main(string[] args)
        {
            ServiceBase.Run(new CpuSensorService(args.Length == 1 && args[0] == "--board-trial-service"));
        }

        protected override void OnStart(string[] args)
        {
            if (!boardTrial)
            {
                worker = new Thread(Run) { IsBackground = true, Name = "LibreHardwareMonitor CPU sensors" };
                worker.Start();
            }
            boardWorker = new Thread(RunBoard) { IsBackground = true, Name = "Motherboard sensors" };
            boardWorker.SetApartmentState(ApartmentState.STA);
            boardWorker.Start();
        }

        protected override void OnStop()
        {
            stopping.Set();
            if (worker != null)
                worker.Join(2000);
            if (boardWorker != null)
                boardWorker.Join(2000);
        }

        static bool DesktopChassis()
        {
            try
            {
                using (var query = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                using (var results = query.Get())
                {
                    if (results.Count != 1)
                        return false;
                    foreach (ManagementObject item in results)
                    using (item)
                    {
                        var ids = item["ChassisTypes"] as ushort[];
                        if (ids == null || ids.Length != 1)
                            return false;
                        int id = ids[0];
                        return (id >= 3 && id <= 7) || id == 13 || id == 15 || id == 16 || id == 35 || id == 36;
                    }
                }
            }
            catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        static string ReadSingleHardwareName(string query, string property)
        {
            using (var search = new ManagementObjectSearcher(query))
            using (var records = search.Get())
            {
                string name = null;
                foreach (ManagementObject processor in records)
                    using (processor)
                    {
                        if (name != null)
                            return null;
                        name = processor[property] as string ?? "";
                    }
                return name;
            }
        }

        void Run()
        {
            string cpu = null;
            using (var source = new LibreCpuSource(cpuOnly: true))
            {
                Serve(
                    CpuSensorBroker.Name,
                    () =>
                    {
                        if (cpu == null)
                            cpu = ReadSingleHardwareName("SELECT Name FROM Win32_Processor", "Name");
                        string package = LibreCpuSource.PackagePath(cpu, 1);
                        if (package == null)
                            return new List<SensorReading>();
                        lock (LibreBoardSource.LibraryAccess)
                            return source
                                .ReadSensors(cpu, 1, true)
                                .Where(row => row.Device == package)
                                .OrderBy(row => row.Metric == SensorMetric.Unknown)
                                .Take(120)
                                .ToList();
                    }
                );
            }
        }

        void RunBoard()
        {
            string board = null;
            LibreBoardSource source = null;
            Serve(
                CpuSensorBroker.BoardPipe,
                () =>
                {
                    if (source == null)
                    {
                        board = ReadSingleHardwareName("SELECT Product FROM Win32_BaseBoard", "Product");
                        var vendor = ReadSingleHardwareName(
                            "SELECT Manufacturer FROM Win32_BaseBoard",
                            "Manufacturer"
                        );
                        if (String.IsNullOrWhiteSpace(board) || String.IsNullOrWhiteSpace(vendor))
                            return new List<SensorReading>();
                        source = new LibreBoardSource(
                            board,
                            vendor,
                            boardTrial ? (Action<string>)WriteBoardTrialDiagnostic : null,
                            DesktopChassis()
                        );
                    }
                    if (!boardTrial && AsusNotebookTelemetry.Supports(board))
                        return AsusNotebookFirmwareSource.Read(board);
                    return source.Read();
                },
                minimumIntervalMs: 1500,
                optionalFallback: boardTrial
                    ? null
                    : new Func<IList<SensorReading>, IList<SensorReading>>(direct =>
                        LibreBoardTelemetry.WithOptionalAsus(board, direct, AsusBoardSource.Read)
                    )
            );
        }

        static void WriteBoardTrialDiagnostic(string message)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "board-trial.log"),
                    message + Environment.NewLine
                );
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static NamedPipeServerStream Listener(string name)
        {
            return new NamedPipeServerStream(
                name,
                PipeDirection.Out,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                0,
                16384,
                CpuSensorBroker.ServerSecurity()
            );
        }

        void Serve(
            string name,
            Func<IList<SensorReading>> read,
            int minimumIntervalMs = 0,
            Func<IList<SensorReading>, IList<SensorReading>> optionalFallback = null
        )
        {
            using (var identity = WindowsIdentity.GetCurrent())
                if (!identity.IsSystem)
                    return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long lastPoll = -minimumIntervalMs;
            // One worker and one direct sample cache for both endpoints. A v3
            // client can never receive an enriched frame cached for a v2 client.
            byte[] frame = null,
                enriched = null;
            IList<SensorReading> readings = null;
            DateTime started = default(DateTime);
            while (!stopping.WaitOne(0))
            {
                try
                {
                    using (var direct = Listener(name))
                    using (
                        var legacy =
                            optionalFallback == null ? null : Listener(CpuSensorBroker.LegacyBoardPipe)
                    )
                    {
                        var first = direct.BeginWaitForConnection(null, null);
                        var second = legacy == null ? null : legacy.BeginWaitForConnection(null, null);
                        int selected = WaitHandle.WaitAny(
                            second == null
                                ? new WaitHandle[] { stopping, first.AsyncWaitHandle }
                                : new WaitHandle[] { stopping, first.AsyncWaitHandle, second.AsyncWaitHandle }
                        );
                        if (selected == 0)
                            return;
                        var pipe = selected == 1 ? direct : legacy;
                        pipe.EndWaitForConnection(selected == 1 ? first : second);
                        if (frame == null || clock.ElapsedMilliseconds - lastPoll >= minimumIntervalMs)
                        {
                            lastPoll = clock.ElapsedMilliseconds;
                            started = DateTime.UtcNow;
                            frame = null;
                            enriched = null;
                            readings = read();
                            if (DateTime.UtcNow - started > TimeSpan.FromMilliseconds(600))
                                readings = new List<SensorReading>();
                            frame = CpuSensorBroker.Encode(readings, started);
                        }
                        if (selected == 2 && enriched == null)
                        {
                            var before = clock.ElapsedMilliseconds;
                            var combined = optionalFallback(readings);
                            enriched =
                                clock.ElapsedMilliseconds - before > 600
                                    ? frame
                                    : CpuSensorBroker.Encode(combined, started);
                        }
                        var reply = selected == 1 ? frame : enriched;
                        var write = pipe.BeginWrite(reply, 0, reply.Length, null, null);
                        if (
                            WaitHandle.WaitAny(new WaitHandle[] { stopping, write.AsyncWaitHandle }, 650) == 1
                        )
                            pipe.EndWrite(write);
                    }
                }
                catch (IOException)
                {
                    if (stopping.WaitOne(250))
                        return;
                }
                catch (UnauthorizedAccessException)
                {
                    if (stopping.WaitOne(1000))
                        return;
                }
                catch (ManagementException)
                {
                    if (stopping.WaitOne(1000))
                        return;
                }
            }
        }
    }
}
