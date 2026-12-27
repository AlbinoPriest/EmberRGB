// SPDX-License-Identifier: GPL-2.0-or-later
// Protocol adapted from OpenRazer razercommon/razerchromacommon/razermouse_driver.
// Copyright (c) 2015 Tim Theede, Terri Cain and OpenRazer contributors.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace EmberRGB
{
    public enum MouseQuery
    {
        Firmware,
        Battery,
        Charging,
        Dpi,
        Stages,
        Polling,
        Idle,
        LowBattery,
    }

    public sealed class MouseReceiverMissingException : IOException
    {
        public MouseReceiverMissingException()
            : base("Connect the Viper V3 Pro wireless receiver and move the mouse to wake it.") { }
    }

    public sealed class RazerReplyException : IOException
    {
        public readonly bool Retryable;

        public RazerReplyException(string message, bool retryable)
            : base(message)
        {
            Retryable = retryable;
        }
    }

    // Read requests may be reissued, but a setting write is sent exactly once.
    // A delayed/corrupt acknowledgement can only trigger another GET, never a SET.
    public static class RazerExchange
    {
        public static byte[] Run(byte[] report, Action<byte[]> send, Func<byte[]> receive, Action<int> delay)
        {
            bool readOnly = (report[8] & 0x80) != 0;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt == 0 || readOnly)
                    send(report);
                delay(60 + attempt * 60);
                try
                {
                    return RazerProtocol.Response(report, receive());
                }
                catch (RazerReplyException e)
                {
                    if (!e.Retryable || attempt == 2)
                        throw;
                }
            }
            throw new IOException("Mouse settings could not be read.");
        }
    }

    public static class RazerProtocol
    {
        public static byte[] Query(MouseQuery query)
        {
            switch (query)
            {
                case MouseQuery.Firmware:
                    return Report(0, 0x81, 2);
                case MouseQuery.Battery:
                    return Report(7, 0x80, 2);
                case MouseQuery.Charging:
                    return Report(7, 0x84, 2);
                case MouseQuery.Dpi:
                    return Report(4, 0x85, 7, 1);
                case MouseQuery.Stages:
                    return Report(4, 0x86, 38, 1);
                case MouseQuery.Polling:
                    return Report(0, 0xC0, 1);
                case MouseQuery.Idle:
                    return Report(7, 0x83, 2);
                case MouseQuery.LowBattery:
                    return Report(7, 0x81, 1);
                default:
                    throw new ArgumentOutOfRangeException("query");
            }
        }

        static byte[] Report(byte cls, byte cmd, byte size, params byte[] args)
        {
            var b = new byte[91];
            b[2] = 0x1F;
            b[6] = size;
            b[7] = cls;
            b[8] = cmd;
            Array.Copy(args, 0, b, 9, args.Length);
            b[89] = Checksum(b);
            return b;
        }

        public static byte[] Dpi(int x, int y)
        {
            if (x < 100 || x > 35000 || y < 100 || y > 35000)
                throw new ArgumentOutOfRangeException("dpi", "DPI must be between 100 and 35000.");
            return Report(4, 5, 7, 1, (byte)(x >> 8), (byte)x, (byte)(y >> 8), (byte)y, 0, 0);
        }

        public static readonly int[] PollingRates = { 125, 500, 1000, 2000, 4000, 8000 };

        public static byte[] Polling(int rate, int storage)
        {
            if (!PollingRates.Contains(rate) || storage < 0 || storage > 1)
                throw new ArgumentOutOfRangeException("rate");
            return Report(0, 0x40, 2, (byte)storage, (byte)(8000 / rate));
        }

        public static byte[] Idle(int seconds)
        {
            if (seconds < 60 || seconds > 900)
                throw new ArgumentOutOfRangeException("seconds");
            return Report(7, 3, 2, (byte)(seconds >> 8), (byte)seconds);
        }

        public static byte Checksum(byte[] b)
        {
            byte crc = 0;
            for (int i = 3; i < 89; i++)
                crc ^= b[i];
            return crc;
        }

        public static byte[] Response(byte[] request, byte[] reply)
        {
            if (
                request == null
                || request.Length != 91
                || reply == null
                || reply.Length != 91
                || reply[0] != 0
                || reply[2] != request[2]
                || reply[3] != 0
                || reply[4] != 0
                || reply[5] != 0
                || reply[6] > 80
                || reply[7] != request[7]
                || reply[8] != request[8]
                || reply[90] != 0
                || reply[89] != Checksum(reply)
            )
            {
                var error = new RazerReplyException(
                    "The receiver is connected, but its settings reply was incomplete. Refresh again; close other mouse configuration apps if this continues.",
                    true
                );
                if (reply != null && reply.Length == 91)
                    error.Data["Report"] =
                        BitConverter.ToString(reply) + " expected checksum=" + Checksum(reply).ToString("X2");
                throw error;
            }
            if (reply[1] != 2)
                throw new RazerReplyException(
                    reply[1] == 4
                            ? "The receiver is connected, but the mouse is not replying. Move the physical mouse to wake it, then refresh."
                        : reply[1] == 1 ? "The mouse is busy. Wait a moment, then refresh."
                        : "The mouse did not accept this settings command. Refresh before trying again.",
                    reply[1] == 1 || reply[1] == 4
                );
            if (reply[6] != request[6])
                throw new RazerReplyException(
                    "The receiver is connected, but its settings reply had an unexpected size. Refresh again.",
                    true
                );
            // The extended polling query declares one byte but its divisor is argument 1
            // in OpenRazer and in the device's fixed 80-byte argument area.
            return reply.Skip(9).Take(80).ToArray();
        }

        public static int U16(byte[] b, int offset)
        {
            return (b[offset] << 8) | b[offset + 1];
        }

        public static int DecodePolling(byte[] b)
        {
            if (
                b == null
                || b.Length < 2
                || b[1] == 0
                || 8000 % b[1] != 0
                || !PollingRates.Contains(8000 / b[1])
            )
                throw new IOException("Unknown wireless polling-rate response.");
            return 8000 / b[1];
        }
    }

    public sealed class QuickMouseState
    {
        public int Polling,
            BatteryRaw = -1;
        public bool Charging,
            ChargeKnown;
        public int BatteryPercent
        {
            get { return (int)Math.Round(BatteryRaw * 100.0 / 255); }
        }
    }

    public sealed class MouseState
    {
        public int DpiX,
            DpiY,
            Polling,
            IdleSeconds,
            ActiveStage;
        public int BatteryRaw = -1,
            LowBatteryRaw = -1;
        public bool Charging,
            ChargeKnown;
        public string Firmware;
        public int[] StageX = new int[0],
            StageY = new int[0];
        public readonly List<string> Notes = new List<string>();
        public int BatteryPercent
        {
            get { return (int)Math.Round(BatteryRaw * 100.0 / 255); }
        }
    }

    [Flags]
    public enum MouseFeatures
    {
        None = 0,
        Battery = 1,
        Dpi = 2,
        Polling = 4,
        Sleep = 8,
        OnboardDetails = 16,
    }

    public sealed class MouseAdapterModel
    {
        internal const string WirelessName = "Viper V3 Pro";
        public readonly string Name;
        public readonly MouseFeatures Features;

        MouseAdapterModel(string name, MouseFeatures features)
        {
            Name = name;
            Features = features;
        }

        public static MouseAdapterModel Identify(HidInfo hid)
        {
            if (hid == null || hid.Vid != 0x1532 || hid.UsagePage != 1 || hid.Usage != 2)
                return null;
            if (hid.Pid == 0x00C0)
                return new MouseAdapterModel("Viper V3 Pro (wired)", MouseFeatures.None);
            if (hid.Pid != 0x00C1)
                return new MouseAdapterModel(
                    String.IsNullOrWhiteSpace(hid.Product) ? "Razer mouse" : hid.Product,
                    MouseFeatures.None
                );
            bool control =
                hid.FeatureLength == 91
                && hid.Release == 0x0101
                && hid.Path != null
                && (
                    hid.Path.IndexOf("&mi_00#", StringComparison.OrdinalIgnoreCase) >= 0
                    || hid.Path.IndexOf("&mi_00&", StringComparison.OrdinalIgnoreCase) >= 0
                );
            var features = control
                ? MouseFeatures.Battery
                    | MouseFeatures.Dpi
                    | MouseFeatures.Polling
                    | MouseFeatures.Sleep
                    | MouseFeatures.OnboardDetails
                : MouseFeatures.None;
            return new MouseAdapterModel("Viper V3 Pro (wireless)", features);
        }
    }

    public sealed class RazerMouse : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(
            string path,
            uint access,
            uint share,
            IntPtr security,
            uint creation,
            uint flags,
            IntPtr template
        );

        [DllImport("hid.dll", SetLastError = true)]
        static extern bool HidD_SetFeature(SafeFileHandle file, byte[] data, int length);

        [DllImport("hid.dll", SetLastError = true)]
        static extern bool HidD_GetFeature(SafeFileHandle file, byte[] data, int length);

        readonly SafeFileHandle handle;
        readonly Mutex ownership;
        bool disposed;

        public static bool IsControlInterface(HidInfo d)
        {
            var model = MouseAdapterModel.Identify(d);
            return model != null && model.Features != MouseFeatures.None;
        }

        // Windows owns the input collection. Zero desired access permits feature reports
        // without opening an input stream, replacing a driver or intercepting input.
        public RazerMouse()
            : this(false) { }

        public RazerMouse(bool describeOtherModels)
        {
            ownership = new Mutex(false, "Local\\EmberRGB.ViperV3Pro.Settings");
            bool acquired = false;
            try
            {
                try
                {
                    acquired = ownership.WaitOne(0);
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }
                if (!acquired)
                    throw new IOException(
                        "Another EmberRGB mouse operation is in progress. Try Refresh again in a moment."
                    );
                var interfaces = describeOtherModels ? Hid.Enumerate(0x1532) : Hid.Enumerate(0x1532, 0x00C1);
                var devices = interfaces.Where(IsControlInterface).ToArray();
                if (devices.Length == 0 && describeOtherModels)
                {
                    var detected = interfaces
                        .Select(MouseAdapterModel.Identify)
                        .Where(model => model != null)
                        .Select(model => model.Name)
                        .Distinct()
                        .ToArray();
                    if (detected.Length > 0)
                        throw new IOException(
                            String.Join(", ", detected)
                                + " detected. Settings require the verified Viper V3 Pro wireless receiver (USB revision 0101)."
                        );
                }
                if (devices.Length == 0)
                    throw new MouseReceiverMissingException();
                if (devices.Length > 1)
                    throw new IOException("Multiple receivers found; connect one Viper V3 Pro receiver.");
                foreach (
                    string name in new[] { "RazerSynapse", "RazerAppEngine", "Razer Synapse", "RzEngineMon" }
                )
                {
                    var found = Process.GetProcessesByName(name);
                    foreach (var process in found)
                        process.Dispose();
                    if (found.Length > 0)
                        throw new IOException(
                            "Close Razer Synapse before using mouse settings, then refresh. EmberRGB does not stop or uninstall Razer services."
                        );
                }
                handle = CreateFile(devices[0].Path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (handle.IsInvalid)
                {
                    int error = Marshal.GetLastWin32Error();
                    handle.Dispose();
                    throw new Win32Exception(error, "Windows could not open the mouse settings interface.");
                }
            }
            catch
            {
                if (acquired)
                    ownership.ReleaseMutex();
                ownership.Dispose();
                throw;
            }
        }

        public byte[] Read(MouseQuery query)
        {
            return Exchange(RazerProtocol.Query(query));
        }

        public QuickMouseState ReadQuickState()
        {
            return ReadQuickState(Read);
        }

        public static QuickMouseState ReadQuickState(Func<MouseQuery, byte[]> read)
        {
            var state = new QuickMouseState
            {
                Polling = RazerProtocol.DecodePolling(read(MouseQuery.Polling)),
            };
            try
            {
                state.BatteryRaw = read(MouseQuery.Battery)[1];
            }
            catch (IOException) { }
            catch (Win32Exception) { }
            try
            {
                var b = read(MouseQuery.Charging);
                if (b[1] <= 1)
                {
                    state.Charging = b[1] == 1;
                    state.ChargeKnown = true;
                }
            }
            catch (IOException) { }
            catch (Win32Exception) { }
            return state;
        }

        public MouseState ReadState()
        {
            return ReadState(Read);
        }

        public static MouseState ReadState(Func<MouseQuery, byte[]> read)
        {
            var state = new MouseState();
            var fw = read(MouseQuery.Firmware);
            state.Firmware = fw[0] + "." + fw[1];
            var dpi = read(MouseQuery.Dpi);
            state.DpiX = RazerProtocol.U16(dpi, 1);
            state.DpiY = RazerProtocol.U16(dpi, 3);
            state.Polling = RazerProtocol.DecodePolling(read(MouseQuery.Polling));
            state.IdleSeconds = RazerProtocol.U16(read(MouseQuery.Idle), 0);
            if (
                state.DpiX < 100
                || state.DpiX > 35000
                || state.DpiY < 100
                || state.DpiY > 35000
                || state.IdleSeconds < 60
                || state.IdleSeconds > 900
            )
                throw new IOException(
                    "The mouse returned unexpected settings values. Refresh before changing settings."
                );
            Optional(state, "Battery", () => state.BatteryRaw = read(MouseQuery.Battery)[1]);
            Optional(
                state,
                "Charging status",
                () =>
                {
                    var b = read(MouseQuery.Charging);
                    if (b[1] > 1)
                        throw new IOException("Unknown charging status.");
                    state.Charging = b[1] == 1;
                    state.ChargeKnown = true;
                }
            );
            Optional(
                state,
                "Low-battery threshold",
                () => state.LowBatteryRaw = read(MouseQuery.LowBattery)[0]
            );
            Optional(
                state,
                "DPI stages",
                () =>
                {
                    var stages = read(MouseQuery.Stages);
                    int count = stages[2];
                    if (count < 1 || count > 5 || stages[1] < 1 || stages[1] > count)
                        throw new IOException("Unknown DPI stage layout.");
                    var x = new int[count];
                    var y = new int[count];
                    for (int i = 0; i < count; i++)
                    {
                        if (stages[3 + i * 7] != i + 1)
                            throw new IOException("Unexpected DPI stage numbering.");
                        x[i] = RazerProtocol.U16(stages, 4 + i * 7);
                        y[i] = RazerProtocol.U16(stages, 6 + i * 7);
                    }
                    state.ActiveStage = stages[1];
                    state.StageX = x;
                    state.StageY = y;
                }
            );
            return state;
        }

        static void Optional(MouseState state, string name, Action read)
        {
            try
            {
                read();
            }
            catch (IOException)
            {
                state.Notes.Add(name + " is temporarily unavailable.");
            }
            catch (Win32Exception)
            {
                state.Notes.Add(name + " is temporarily unavailable.");
            }
        }

        public void SetDpi(int x, int y)
        {
            Exchange(RazerProtocol.Dpi(x, y));
            var b = Read(MouseQuery.Dpi);
            if (RazerProtocol.U16(b, 1) != x || RazerProtocol.U16(b, 3) != y)
                throw new IOException(
                    "DPI readback did not match. Refresh to check the current mouse settings."
                );
        }

        public void SetPolling(int hz)
        {
            Exchange(RazerProtocol.Polling(hz, 0));
            Exchange(RazerProtocol.Polling(hz, 1));
            Thread.Sleep(150); // Allow the wireless link to settle before querying it.
            if (Read(MouseQuery.Polling)[1] != 8000 / hz)
                throw new IOException(
                    "Polling-rate readback did not match. Refresh to check the current mouse settings."
                );
        }

        public void SetIdle(int seconds)
        {
            Exchange(RazerProtocol.Idle(seconds));
            if (RazerProtocol.U16(Read(MouseQuery.Idle), 0) != seconds)
                throw new IOException(
                    "Sleep-time readback did not match. Refresh to check the current mouse settings."
                );
        }

        byte[] Exchange(byte[] report)
        {
            return RazerExchange.Run(
                report,
                b =>
                {
                    if (!HidD_SetFeature(handle, b, b.Length))
                        throw new Win32Exception(
                            Marshal.GetLastWin32Error(),
                            "Mouse feature request failed."
                        );
                },
                () =>
                {
                    var reply = new byte[91];
                    if (!HidD_GetFeature(handle, reply, reply.Length))
                        throw new Win32Exception(
                            Marshal.GetLastWin32Error(),
                            "Mouse feature response failed."
                        );
                    return reply;
                },
                Thread.Sleep
            );
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            handle.Dispose();
            ownership.ReleaseMutex();
            ownership.Dispose();
        }
    }
}
