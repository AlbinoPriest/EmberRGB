using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace EmberRGB
{
    [DataContract]
    public sealed class UpdateManifest
    {
        [DataMember]
        public int Schema,
            ControlProtocol;

        [DataMember]
        public string Product,
            Version,
            MinimumHost,
            Archive,
            Sha256;

        [DataMember]
        public Dictionary<string, string> Files;
    }

    [DataContract]
    sealed class ReleaseAsset
    {
        [DataMember(Name = "name")]
        public string Name = null;
    }

    [DataContract]
    sealed class UpdateRelease
    {
        [DataMember(Name = "tag_name")]
        public string Tag = null;

        [DataMember(Name = "draft")]
        public bool Draft = false;

        [DataMember(Name = "prerelease")]
        public bool Prerelease = false;

        [DataMember(Name = "assets")]
        public ReleaseAsset[] Assets = null;
    }

    public sealed class UpdateOffer
    {
        public string Repository,
            Tag;
        public UpdateManifest Manifest;
        public string ManifestName;
    }

    public static class UpdateFiles
    {
        public static readonly string InstallRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "EmberRGB"
        );
        public static bool SetupManaged
        {
            get
            {
                using (
                    var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                        @"Software\EmberRGB\Installer\Files"
                    )
                )
                    return key != null && key.ValueCount > 0;
            }
        }
        public static readonly string CacheRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EmberRGB",
            "Updates"
        );

        public static T Decode<T>(byte[] bytes)
        {
            if (bytes.Length > 1024 * 1024)
                throw new InvalidDataException("Update metadata is too large.");
            using (var stream = new MemoryStream(bytes))
                return (T)
                    new DataContractJsonSerializer(
                        typeof(T),
                        new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }
                    ).ReadObject(stream);
        }

        public static byte[] Encode<T>(T value)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(
                    typeof(T),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }
                ).WriteObject(stream, value);
                return stream.ToArray();
            }
        }

        public static Version VersionOf(string value)
        {
            if (value == null || !Regex.IsMatch(value, @"\A\d{1,4}\.\d{1,4}\.\d{1,4}\z"))
                throw new InvalidDataException("Invalid release version.");
            return new Version(value);
        }

        public static string Hash(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static bool Digest(string value)
        {
            return value != null && Regex.IsMatch(value, @"\A[0-9a-fA-F]{64}\z");
        }

        public static bool SafeName(string name)
        {
            return name != null
                && name.Length < 240
                && !name.StartsWith("/")
                && !name.EndsWith("/")
                && !name.Contains("\\")
                && name.Split('/')
                    .All(part =>
                        Regex.IsMatch(part, @"\A[A-Za-z0-9][A-Za-z0-9._ -]*\z")
                        && !part.EndsWith(".")
                        && !part.EndsWith(" ")
                        && !Regex.IsMatch(
                            part,
                            @"\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",
                            RegexOptions.IgnoreCase
                        )
                    );
        }

        public static void NoLinks(string path)
        {
            for (
                string current = Path.GetFullPath(path);
                !String.IsNullOrEmpty(current);
                current = Path.GetDirectoryName(current)
            )
            {
                if (
                    (File.Exists(current) || Directory.Exists(current))
                    && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0
                )
                    throw new IOException("Updates do not follow redirected files or folders.");
            }
        }

        public static string Within(string root, string name)
        {
            if (!SafeName(name))
                throw new InvalidDataException("Unsafe update filename.");
            string full = Path.GetFullPath(
                Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar))
            );
            if (
                !full.StartsWith(
                    Path.GetFullPath(root).TrimEnd('\\') + "\\",
                    StringComparison.OrdinalIgnoreCase
                )
            )
                throw new InvalidDataException("Update path escapes its folder.");
            NoLinks(full);
            return full;
        }

        public static void Validate(UpdateManifest m, string product, Version host)
        {
            if (
                m == null
                || m.Schema != 1
                || m.Product != product
                || (product != "EmberRGB" && product != "AmbientLite")
                || m.ControlProtocol != 1
                || VersionOf(m.MinimumHost) > host
                || !SafeName(m.Archive)
                || m.Archive.Contains('/')
                || !m.Archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                || !Digest(m.Sha256)
                || m.Files == null
                || m.Files.Count < 3
                || m.Files.Count > 1024
            )
                throw new InvalidDataException(
                    "This release is incomplete or incompatible with this EmberRGB version."
                );
            VersionOf(m.Version);
            var libreRuntime = new HashSet<string>(StringComparer.Ordinal)
            {
                "LibreHardwareMonitor/LibreHardwareMonitorLib.dll",
                "LibreHardwareMonitor/BlackSharp.Core.dll",
                "LibreHardwareMonitor/DiskInfoToolkit.dll",
                "LibreHardwareMonitor/HidSharp.dll",
                "LibreHardwareMonitor/RAMSPDToolkit-NDD.dll",
                "LibreHardwareMonitor/System.Buffers.dll",
                "LibreHardwareMonitor/System.Memory.dll",
                "LibreHardwareMonitor/System.Numerics.Vectors.dll",
                "LibreHardwareMonitor/System.Runtime.CompilerServices.Unsafe.dll",
            };
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in m.Files)
            {
                if (!SafeName(entry.Key) || !names.Add(entry.Key) || !Digest(entry.Value))
                    throw new InvalidDataException("Invalid update file list.");
                if (
                    product == "AmbientLite"
                    && !(
                        entry.Key == "AmbientLite.exe"
                        || entry.Key == "LICENSE"
                        || entry.Key == "SwooshDrop-LICENSE.txt"
                        || entry.Key == "README.md"
                        || entry.Key == "installed.marker"
                        || entry.Key.StartsWith("docs/", StringComparison.Ordinal)
                    )
                )
                    throw new InvalidDataException("Unexpected companion file.");
                if (
                    product == "EmberRGB"
                    && !(
                        new[]
                        {
                            "EmberRGB.exe",
                            "EmberRGB.Network.exe",
                            "EmberRGB.Update.exe",
                            "EmberRGB.HomeAssistant.exe",
                            "EmberRGB.CpuSensors.exe",
                            "Install-CpuSensors.ps1",
                            "LICENSE",
                            "THIRD-PARTY-NOTICES.md",
                            "README.md",
                            "Install.ps1",
                            "Measure-Resources.ps1",
                            "Measure-FullStack.ps1",
                        }.Contains(entry.Key)
                        || libreRuntime.Contains(entry.Key)
                        || entry.Key.StartsWith("AmbientLite/", StringComparison.Ordinal)
                        || entry.Key.StartsWith("docs/", StringComparison.Ordinal)
                        || entry.Key.StartsWith("licenses/", StringComparison.Ordinal)
                    )
                )
                    throw new InvalidDataException("Unexpected app file.");
            }
            if (
                product == "EmberRGB"
                && libreRuntime.Overlaps(m.Files.Keys)
                && !libreRuntime.IsSubsetOf(m.Files.Keys)
            )
                throw new InvalidDataException("The LibreHardwareMonitor runtime is incomplete.");
            foreach (
                string required in product == "AmbientLite"
                    ? new[] { "AmbientLite.exe", "LICENSE", "SwooshDrop-LICENSE.txt", "installed.marker" }
                    : new[]
                    {
                        "EmberRGB.exe",
                        "EmberRGB.Network.exe",
                        "EmberRGB.Update.exe",
                        "LICENSE",
                        "THIRD-PARTY-NOTICES.md",
                        "AmbientLite/AmbientLite.exe",
                        "AmbientLite/LICENSE",
                        "AmbientLite/SwooshDrop-LICENSE.txt",
                        "AmbientLite/installed.marker",
                    }
            )
                if (!m.Files.ContainsKey(required))
                    throw new InvalidDataException("Required update files are missing.");
            if (
                product == "EmberRGB"
                && VersionOf(m.Version) >= new Version(0, 13, 0)
                && !m.Files.ContainsKey("EmberRGB.HomeAssistant.exe")
            )
                throw new InvalidDataException("The Home Assistant helper is missing from this release.");
        }

        public static void Extract(string archive, string output, UpdateManifest manifest)
        {
            if (!String.Equals(Hash(archive), manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The download checksum did not match. Nothing was installed.");
            NoLinks(output);
            Directory.CreateDirectory(output);
            long total = 0;
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var zip = ZipFile.OpenRead(archive))
            {
                if (zip.Entries.Count > 2048)
                    throw new InvalidDataException("Too many archive entries.");
                string prefix = null;
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName;
                    if (name.Contains('\\') || name.StartsWith("/") || name.Contains(':'))
                        throw new InvalidDataException("Unsafe archive entry.");
                    int slash = name.IndexOf('/');
                    if (slash < 1)
                        throw new InvalidDataException("A release must have one package folder.");
                    string folder = name.Substring(0, slash);
                    if (prefix == null)
                        prefix = folder;
                    if (folder != prefix || !SafeName(folder))
                        throw new InvalidDataException("Mixed archive roots.");
                    name = name.Substring(slash + 1);
                    if (name.Length == 0 || name.EndsWith("/"))
                    {
                        if (name.Length > 0 && !SafeName(name.TrimEnd('/')))
                            throw new InvalidDataException("Unsafe archive directory.");
                        continue;
                    }
                    if (
                        !manifest.Files.ContainsKey(name)
                        || !found.Add(name)
                        || entry.Length > 64 * 1024 * 1024
                        || (total += entry.Length) > 200 * 1024 * 1024
                    )
                        throw new InvalidDataException("Unexpected or oversized archive content.");
                    if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                        throw new InvalidDataException("Links are not update files.");
                    string target = Within(output, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var source = entry.Open())
                    using (var destination = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                    {
                        var buffer = new byte[8192];
                        long written = 0;
                        int count;
                        while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if ((written += count) > entry.Length || written > 64 * 1024 * 1024)
                                throw new InvalidDataException("Expanded file exceeds its declared size.");
                            destination.Write(buffer, 0, count);
                        }
                        if (written != entry.Length)
                            throw new InvalidDataException("Truncated archive entry.");
                    }
                    if (
                        !String.Equals(Hash(target), manifest.Files[name], StringComparison.OrdinalIgnoreCase)
                    )
                        throw new InvalidDataException("An extracted file checksum did not match.");
                }
            }
            if (found.Count != manifest.Files.Count)
                throw new InvalidDataException("The archive is missing files.");
        }

        public static void VerifyPayload(string payload, UpdateManifest manifest)
        {
            foreach (var entry in manifest.Files)
                if (
                    !String.Equals(
                        Hash(Within(payload, entry.Key)),
                        entry.Value,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    throw new InvalidDataException("Staged update content changed. Download it again.");
            string exe = Path.Combine(
                payload,
                manifest.Product == "AmbientLite" ? "AmbientLite.exe" : "EmberRGB.exe"
            );
            if (
                new Version(FileVersionInfo.GetVersionInfo(exe).FileVersion)
                != new Version(manifest.Version + ".0")
            )
                throw new InvalidDataException("The executable does not match the release version.");
        }

        public static bool KeepNewerCompanion(string payload, string destination)
        {
            string newer = Path.Combine(destination, "AmbientLite", "AmbientLite.exe"),
                bundled = Path.Combine(payload, "AmbientLite", "AmbientLite.exe");
            if (!File.Exists(newer) || !File.Exists(bundled))
                return false;
            NoLinks(newer);
            NoLinks(bundled);
            var current = FileVersionInfo.GetVersionInfo(newer);
            var candidate = FileVersionInfo.GetVersionInfo(bundled);
            return new Version(
                    current.FileMajorPart,
                    current.FileMinorPart,
                    current.FileBuildPart,
                    current.FilePrivatePart
                )
                > new Version(
                    candidate.FileMajorPart,
                    candidate.FileMinorPart,
                    candidate.FileBuildPart,
                    candidate.FilePrivatePart
                );
        }

        public static void Apply(string payload, string destination, string backup, UpdateManifest manifest)
        {
            NoLinks(destination);
            NoLinks(backup);
            VerifyPayload(payload, manifest);
            Directory.CreateDirectory(destination);
            Directory.CreateDirectory(backup);
            bool keepEngine = manifest.Product == "EmberRGB" && KeepNewerCompanion(payload, destination);
            var changed = new List<string>();
            var existed = new HashSet<string>();
            try
            {
                foreach (var entry in manifest.Files)
                {
                    if (keepEngine && entry.Key.StartsWith("AmbientLite/", StringComparison.Ordinal))
                        continue;
                    string target = Within(destination, entry.Key),
                        saved = Within(backup, entry.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (File.Exists(target))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(saved));
                        File.Copy(target, saved, false);
                        existed.Add(entry.Key);
                    }
                    string temporary = target + ".update-" + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.Copy(Within(payload, entry.Key), temporary, false);
                        if (existed.Contains(entry.Key))
                            File.Replace(temporary, target, null);
                        else
                            File.Move(temporary, target);
                        changed.Add(entry.Key);
                    }
                    finally
                    {
                        if (File.Exists(temporary))
                            File.Delete(temporary);
                    }
                }
            }
            catch
            {
                foreach (string name in changed.AsEnumerable().Reverse())
                {
                    try
                    {
                        string target = Within(destination, name);
                        if (existed.Contains(name))
                            File.Copy(Within(backup, name), target, true);
                        else if (File.Exists(target))
                            File.Delete(target);
                    }
                    catch { }
                }
                throw;
            }
        }
    }

    public static class UpdateFeed
    {
        static byte[] PublicRead(string url, int limit)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "EmberRGB-update-check";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            using (var response = request.GetResponse())
            using (var input = response.GetResponseStream())
            using (var output = new MemoryStream())
            {
                var buffer = new byte[8192];
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + n > limit)
                        throw new IOException("Update response is too large.");
                    output.Write(buffer, 0, n);
                }
                return output.ToArray();
            }
        }

        static byte[] ReadAsset(string repo, string tag, string name)
        {
            if (!UpdateFiles.SafeName(name) || name.Contains('/'))
                throw new InvalidDataException("Invalid release asset.");
            string url =
                "https://github.com/"
                + repo
                + "/releases/download/"
                + Uri.EscapeDataString(tag)
                + "/"
                + Uri.EscapeDataString(name);
            return PublicRead(url, name.EndsWith(".zip") ? 100 * 1024 * 1024 : 1024 * 1024);
        }

        static void Asset(string repo, string tag, string name, string destination)
        {
            File.WriteAllBytes(destination, ReadAsset(repo, tag, name));
        }

        public static UpdateOffer Find(string product, Version current, Version host)
        {
            string repo = RepositoryFor(product);
            byte[] data = PublicRead(
                "https://api.github.com/repos/" + repo + "/releases?per_page=20",
                1024 * 1024
            );
            return SelectOffer(product, current, host, data, ReadAsset);
        }

        static string RepositoryFor(string product)
        {
            if (product == "EmberRGB")
                return "AlbinoPriest/EmberRGB";
            if (product == "AmbientLite")
                return "AlbinoPriest/ambientlite";
            throw new ArgumentException("Unknown update product.", "product");
        }

        // Separate transport from release policy so tests exercise the real GitHub response shape.
        internal static UpdateOffer SelectOffer(
            string product,
            Version current,
            Version host,
            byte[] data,
            Func<string, string, string, byte[]> readAsset
        )
        {
            string repo = RepositoryFor(product);
            string manifestName =
                product == "EmberRGB" ? "EmberRGB-update.json" : "AmbientLite-companion-update.json";
            var releases = UpdateFiles.Decode<UpdateRelease[]>(data);
            UpdateRelease best = null;
            Version newest = current;
            foreach (var release in releases)
            {
                if (release == null || release.Draft || release.Assets == null || release.Tag == null)
                    continue;
                // The companion also publishes preview-tagged compatible bundles.
                if (
                    product == "EmberRGB"
                    && (release.Prerelease || release.Tag.EndsWith("-preview", StringComparison.Ordinal))
                )
                    continue;
                if (!Regex.IsMatch(release.Tag, @"\Av?[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}(-preview)?\z"))
                    continue;
                if (!release.Assets.Any(a => a != null && a.Name == manifestName))
                    continue;
                var version = UpdateFiles.VersionOf(release.Tag.TrimStart('v').Split('-')[0]);
                if (version <= newest)
                    continue;
                best = release;
                newest = version;
            }
            if (best == null)
                return null;
            var bytes = readAsset(repo, best.Tag, manifestName);
            var manifest = UpdateFiles.Decode<UpdateManifest>(bytes);
            UpdateFiles.Validate(manifest, product, host);
            if (best.Tag.TrimStart('v').Split('-')[0] != manifest.Version)
                throw new InvalidDataException("Release tag and manifest version differ.");
            if (!best.Assets.Any(a => a != null && a.Name == manifest.Archive))
                throw new InvalidDataException("Release package is missing.");
            return new UpdateOffer
            {
                Repository = repo,
                Tag = best.Tag,
                Manifest = manifest,
                ManifestName = manifestName,
            };
        }

        internal static string ReleaseUrl(UpdateOffer offer)
        {
            if (
                offer == null
                || offer.Repository != "AlbinoPriest/EmberRGB"
                || !Regex.IsMatch(offer.Tag ?? "", @"\Av?[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}\z")
            )
                throw new InvalidDataException("Invalid desktop release.");
            return "https://github.com/AlbinoPriest/EmberRGB/releases/tag/" + offer.Tag;
        }

        public static string Prepare(UpdateOffer offer)
        {
            string folder = UpdateCache.Create(UpdateFiles.CacheRoot);
            try
            {
                string archive = Path.Combine(folder, offer.Manifest.Archive);
                Asset(offer.Repository, offer.Tag, offer.Manifest.Archive, archive);
                UpdateFiles.Extract(archive, Path.Combine(folder, "payload"), offer.Manifest);
                UpdateFiles.VerifyPayload(Path.Combine(folder, "payload"), offer.Manifest);
                File.WriteAllBytes(Path.Combine(folder, "plan.json"), UpdateFiles.Encode(offer.Manifest));
                File.Copy(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "EmberRGB.Update.exe"),
                    Path.Combine(folder, "Updater.exe")
                );
                return Path.GetFileName(folder);
            }
            catch
            {
                UpdateCache.Discard(folder);
                throw;
            }
        }
    }

    // Only remove stages we created. A backup may be the user's last working install.
    internal static class UpdateCache
    {
        const string Marker = ".ember-download";

        internal static string Create(string root)
        {
            UpdateFiles.NoLinks(root);
            string folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, Marker), Path.GetFileName(folder));
            return folder;
        }

        internal static void Prune(string root, DateTime now)
        {
            try
            {
                UpdateFiles.NoLinks(root);
                if (!Directory.Exists(root))
                    return;
                foreach (string folder in Directory.EnumerateDirectories(root))
                    Discard(folder, now.AddDays(-7));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static void Discard(string folder, DateTime? cutoff = null)
        {
            try
            {
                Guid id;
                if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out id))
                    return;
                string marker = Path.Combine(folder, Marker);
                UpdateFiles.NoLinks(marker);
                var info = new FileInfo(marker);
                if (
                    !info.Exists
                    || info.Length != 32
                    || (cutoff.HasValue && info.LastWriteTimeUtc >= cutoff.Value)
                    || File.ReadAllText(marker) != id.ToString("N")
                    || Directory.Exists(Path.Combine(folder, "backup"))
                )
                    return;
                // Inspect the complete tree before deleting anything. Never cross a junction.
                var pending = new Stack<string>();
                pending.Push(folder);
                while (pending.Count != 0)
                    foreach (string entry in Directory.EnumerateFileSystemEntries(pending.Pop()))
                    {
                        var attributes = File.GetAttributes(entry);
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                            return;
                        if ((attributes & FileAttributes.Directory) != 0)
                            pending.Push(entry);
                    }
                Directory.Delete(folder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
