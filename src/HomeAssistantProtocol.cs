using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace EmberRGB
{
    [DataContract]
    public sealed class HomeAssistantConfiguration
    {
        [DataMember]
        public string Host = "";

        [DataMember]
        public int Port = 8883;

        [DataMember]
        public bool Tls = true;

        [DataMember]
        public string Username = "";

        [DataMember]
        public string Password = "";

        [DataMember]
        public bool AllowShutdown;

        [DataMember]
        public bool AllowRustDesk;

        [DataMember]
        public bool Enabled;

        public string Validate()
        {
            if (!Enabled)
                return null;
            if (
                String.IsNullOrWhiteSpace(Host)
                || Host.Length > 253
                || Uri.CheckHostName(Host) == UriHostNameType.Unknown
            )
                return "Enter a broker host name or IP address, without a URL or port.";
            if (Port < 1 || Port > 65535)
                return "Broker port must be between 1 and 65535.";
            if ((Username ?? "").Length > 128 || (Password ?? "").Length > 512)
                return "Broker credentials are too long.";
            if (!String.IsNullOrEmpty(Password) && String.IsNullOrEmpty(Username))
                return "A broker username is required when using a password.";
            return null;
        }

        public HomeAssistantConfiguration Redacted()
        {
            return new HomeAssistantConfiguration
            {
                Host = Host,
                Port = Port,
                Tls = Tls,
                Username = Username,
                Password = "",
                AllowShutdown = AllowShutdown,
                AllowRustDesk = AllowRustDesk,
                Enabled = Enabled,
            };
        }
    }

    [DataContract]
    public sealed class HomeAssistantCommand
    {
        [DataMember(Name = "id")]
        public string Id;

        [DataMember(Name = "action")]
        public string Action;

        [DataMember(Name = "issued_at")]
        public long IssuedAt;

        [DataMember(Name = "expires_at")]
        public long ExpiresAt;
    }

    [DataContract]
    public sealed class HomeAssistantStatus
    {
        [DataMember]
        public bool Installed;

        [DataMember]
        public string ServiceVersion = "";

        [DataMember]
        public bool Connected;

        [DataMember]
        public bool RequestSucceeded;

        [DataMember]
        public string State = "Not configured";

        [DataMember]
        public string Result = "";

        [DataMember]
        public string LastRequestId = "";

        [DataMember]
        public string RustDesk = "Not checked";

        [DataMember]
        public bool ShutdownPending;

        [DataMember]
        public string Topic = "";

        [DataMember]
        public bool HasPassword;

        [DataMember]
        public HomeAssistantConfiguration Configuration;
    }

    [DataContract]
    public sealed class HomeAssistantPipeRequest
    {
        [DataMember]
        public string Operation;

        [DataMember]
        public HomeAssistantConfiguration Configuration;

        [DataMember]
        public bool ReplacePassword;
    }

    public static class HomeAssistantJson
    {
        public static byte[] Write<T>(T value)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
                return stream.ToArray();
            }
        }

        public static T Read<T>(byte[] value)
        {
            if (value == null || value.Length == 0 || value.Length > 16384)
                throw new InvalidDataException("Invalid message length.");
            using (var stream = new MemoryStream(value))
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }
    }

    public sealed class HomeAssistantCommandGuard
    {
        readonly Dictionary<string, long> seen = new Dictionary<string, long>(StringComparer.Ordinal);
        public static long UnixNow
        {
            get
            {
                return (long)
                    (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            }
        }

        public bool Accept(HomeAssistantCommand command, bool retained, long now, out string reason)
        {
            reason = "Rejected command";
            if (retained)
            {
                reason = "Retained commands are not accepted";
                return false;
            }
            if (
                command == null
                || command.Id == null
                || !Regex.IsMatch(command.Id, @"\A[a-zA-Z0-9_-]{16,80}\z")
            )
                return false;
            if (
                command.Action != "shutdown"
                && command.Action != "prepare_remote_access"
                && command.Action != "cancel_shutdown"
            )
            {
                reason = "Action is not permitted";
                return false;
            }
            if (
                command.IssuedAt < now - 60
                || command.IssuedAt > now + 5
                || command.ExpiresAt <= now
                || command.ExpiresAt > command.IssuedAt + 60
                || command.ExpiresAt <= command.IssuedAt
            )
            {
                reason = "Command expired or has an invalid timestamp";
                return false;
            }
            var expired = new List<string>();
            foreach (var item in seen)
                if (item.Value < now)
                    expired.Add(item.Key);
            foreach (string id in expired)
                seen.Remove(id);
            if (seen.ContainsKey(command.Id))
            {
                reason = "Duplicate command";
                return false;
            }
            if (seen.Count >= 1024)
            {
                reason = "Command rate limit reached";
                return false;
            }
            seen.Add(command.Id, now + 120);
            reason = null;
            return true;
        }
    }
}
