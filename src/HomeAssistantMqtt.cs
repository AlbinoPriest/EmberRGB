using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;

namespace EmberRGB
{
    // Small MQTT 3.1.1 client for one fixed subscription. No external runtime,
    // wildcard commands, offline queue, QoS 2, or certificate-validation bypass.
    public sealed class HomeAssistantMqtt : IDisposable
    {
        readonly object gate = new object();
        TcpClient client;
        Stream stream;
        Timer keepalive;
        bool disposed;
        long lastPacket;
        public Action<string, byte[], bool> Message;

        static byte[] Utf8(string value)
        {
            byte[] text = Encoding.UTF8.GetBytes(value ?? "");
            if (text.Length > 65535)
                throw new InvalidDataException("MQTT string is too long.");
            var result = new byte[text.Length + 2];
            result[0] = (byte)(text.Length >> 8);
            result[1] = (byte)text.Length;
            Buffer.BlockCopy(text, 0, result, 2, text.Length);
            return result;
        }

        static void Append(MemoryStream output, byte[] bytes)
        {
            output.Write(bytes, 0, bytes.Length);
        }

        public void Connect(HomeAssistantConfiguration config, string id, string availability, string command)
        {
            string invalid = config.Validate();
            if (invalid != null)
                throw new InvalidDataException(invalid);
            client = new TcpClient();
            var connecting = client.BeginConnect(config.Host, config.Port, null, null);
            if (!connecting.AsyncWaitHandle.WaitOne(6000))
            {
                client.Close();
                throw new IOException("Broker connection timed out.");
            }
            client.EndConnect(connecting);
            client.NoDelay = true;
            stream = client.GetStream();
            stream.WriteTimeout = 6000;
            stream.ReadTimeout = 10000;
            if (config.Tls)
            {
                var tls = new SslStream(stream, false);
                tls.ReadTimeout = 10000;
                tls.WriteTimeout = 6000;
                tls.AuthenticateAsClient(config.Host, null, SslProtocols.Tls12, true);
                stream = tls;
            }
            using (var body = new MemoryStream())
            {
                Append(body, Utf8("MQTT"));
                body.WriteByte(4);
                byte flags = 0x26;
                if (!String.IsNullOrEmpty(config.Username))
                    flags |= 0x80;
                if (!String.IsNullOrEmpty(config.Password))
                    flags |= 0x40;
                body.WriteByte(flags);
                body.WriteByte(0);
                body.WriteByte(30);
                Append(body, Utf8(id));
                Append(body, Utf8(availability));
                Append(body, Utf8("offline"));
                if ((flags & 0x80) != 0)
                    Append(body, Utf8(config.Username));
                if ((flags & 0x40) != 0)
                    Append(body, Utf8(config.Password));
                Send(0x10, body.ToArray());
            }
            byte type;
            byte[] packet = Read(out type);
            if (type != 0x20 || packet.Length != 2 || packet[1] != 0)
                throw new IOException("Broker rejected the connection. Check credentials and access rules.");
            using (var body = new MemoryStream())
            {
                body.WriteByte(0);
                body.WriteByte(1);
                Append(body, Utf8(command));
                body.WriteByte(1);
                Append(body, Utf8("homeassistant/status"));
                body.WriteByte(0);
                Send(0x82, body.ToArray());
            }
            for (int pending = 0; ; pending++)
            {
                packet = Read(out type);
                if (type == 0x90)
                    break;
                if (pending >= 32 || (type >> 4) != 3)
                    throw new IOException("Unexpected broker subscription response.");
                ReceivePublish(type, packet);
            }
            if (packet.Length != 4 || packet[0] != 0 || packet[1] != 1 || packet[2] > 1 || packet[3] > 1)
                throw new IOException("Broker rejected the command subscription.");
            stream.ReadTimeout = Timeout.Infinite;
            Publish(availability, "online", true);
            keepalive = new Timer(
                o =>
                {
                    try
                    {
                        if (
                            System.Diagnostics.Stopwatch.GetTimestamp() - Interlocked.Read(ref lastPacket)
                            > 60L * System.Diagnostics.Stopwatch.Frequency
                        )
                        {
                            Dispose();
                            return;
                        }
                        Send(0xC0, new byte[0]);
                    }
                    catch
                    {
                        Dispose();
                    }
                },
                null,
                15000,
                15000
            );
        }

        public void Publish(string topic, string value, bool retain)
        {
            using (var body = new MemoryStream())
            {
                Append(body, Utf8(topic));
                Append(body, Encoding.UTF8.GetBytes(value ?? ""));
                Send((byte)(retain ? 0x31 : 0x30), body.ToArray());
            }
        }

        public void Receive(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                byte type;
                byte[] packet = Read(out type);
                if ((type >> 4) == 3)
                    ReceivePublish(type, packet);
                else if (type == 0xD0)
                {
                    if (packet.Length != 0)
                        throw new IOException("Invalid ping response.");
                }
                else if (type == 0xE0)
                    throw new IOException("Broker disconnected.");
                else
                    throw new IOException("Unexpected broker packet.");
            }
        }

        void ReceivePublish(byte type, byte[] packet)
        {
            int qos = (type >> 1) & 3;
            if (qos > 1)
                throw new IOException("Unsupported command delivery mode.");
            if (packet.Length < 2)
                throw new IOException("Invalid broker packet.");
            int count = (packet[0] << 8) | packet[1],
                offset = 2 + count;
            if (count == 0 || count > 512 || offset > packet.Length)
                throw new IOException("Invalid command topic.");
            string topic = new UTF8Encoding(false, true).GetString(packet, 2, count);
            ushort id = 0;
            if (qos == 1)
            {
                if (offset + 2 > packet.Length)
                    throw new IOException("Invalid command packet.");
                id = (ushort)((packet[offset] << 8) | packet[offset + 1]);
                offset += 2;
                if (id == 0)
                    throw new IOException("Invalid packet identifier.");
            }
            byte[] value = new byte[packet.Length - offset];
            Buffer.BlockCopy(packet, offset, value, 0, value.Length);
            if (Message != null)
                Message(topic, value, (type & 1) != 0);
            if (qos == 1)
                Send(0x40, new[] { (byte)(id >> 8), (byte)id });
        }

        void Send(byte type, byte[] body)
        {
            lock (gate)
            {
                if (disposed || stream == null)
                    throw new ObjectDisposedException("MQTT");
                if (body.Length > 16384)
                    throw new InvalidDataException("MQTT message is too long.");
                stream.WriteByte(type);
                int remaining = body.Length;
                do
                {
                    byte digit = (byte)(remaining % 128);
                    remaining /= 128;
                    if (remaining > 0)
                        digit |= 128;
                    stream.WriteByte(digit);
                } while (remaining > 0);
                stream.Write(body, 0, body.Length);
                stream.Flush();
            }
        }

        byte[] Read(out byte type)
        {
            int first = stream.ReadByte();
            if (first < 0)
                throw new EndOfStreamException();
            type = (byte)first;
            int length = 0,
                multiplier = 1;
            for (int i = 0; i < 4; i++)
            {
                int digit = stream.ReadByte();
                if (digit < 0)
                    throw new EndOfStreamException();
                length += (digit & 127) * multiplier;
                if (length > 16384)
                    throw new IOException("Broker packet exceeds the size limit.");
                if ((digit & 128) == 0)
                {
                    var packet = new byte[length];
                    for (int read = 0; read < length; )
                    {
                        int next = stream.Read(packet, read, length - read);
                        if (next == 0)
                            throw new EndOfStreamException();
                        read += next;
                    }
                    Interlocked.Exchange(ref lastPacket, System.Diagnostics.Stopwatch.GetTimestamp());
                    return packet;
                }
                multiplier *= 128;
            }
            throw new IOException("Invalid MQTT remaining length.");
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed)
                    return;
                disposed = true;
                if (keepalive != null)
                    keepalive.Dispose();
                try
                {
                    if (client != null)
                        client.Close();
                }
                catch { }
                try
                {
                    if (stream != null)
                        stream.Dispose();
                }
                catch { }
            }
        }
    }
}
