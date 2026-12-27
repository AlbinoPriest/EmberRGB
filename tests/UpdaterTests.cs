using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using EmberRGB;

static class UpdaterTests
{
    static void Check(bool value, string reason)
    {
        if (!value)
            throw new Exception(reason);
    }

    static void Reject(Action action, string reason)
    {
        bool rejected = false;
        try
        {
            action();
        }
        catch
        {
            rejected = true;
        }
        Check(rejected, reason);
    }

    static void CheckCache(string root)
    {
        var old = UpdateCache.Create(root);
        var retained = UpdateCache.Create(root);
        var unknown = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
        Directory.CreateDirectory(Path.Combine(retained, "backup"));
        File.WriteAllText(Path.Combine(old, "incomplete.zip"), "partial");
        UpdateCache.Prune(root, DateTime.UtcNow);
        Check(Directory.Exists(old), "Fresh download removed");
        UpdateCache.Prune(root, DateTime.UtcNow.AddDays(8));
        Check(
            !Directory.Exists(old) && Directory.Exists(unknown) && Directory.Exists(retained),
            "Download retention"
        );
        var failed = UpdateCache.Create(root);
        UpdateCache.Discard(failed);
        Check(!Directory.Exists(failed), "Failed download retained");
    }

    static void CheckReleaseSelection(UpdateManifest manifest)
    {
        var host = new Version(0, 12, 0);
        string listing = @"[{'tag_name':'v9.0.0','draft':true,'assets':[{'name':'EmberRGB-update.json'}]},
            {'tag_name':'v8.0.0','prerelease':true,'assets':[{'name':'EmberRGB-update.json'}]},
            {'tag_name':'7.0.0-preview','assets':[{'name':'EmberRGB-update.json'}]},
            {'tag_name':'v0.12.0','assets':[{'name':'EmberRGB-update.json'},{'name':'package.zip'}]},
            {'tag_name':'v0.1.0','assets':[{'name':'EmberRGB-update.json'}]}]".Replace('\'', '"');
        var bytes = System.Text.Encoding.UTF8.GetBytes(listing);
        var candidate = UpdateFiles.Decode<UpdateManifest>(UpdateFiles.Encode(manifest));
        candidate.Version = "0.12.0";
        candidate.Archive = "package.zip";
        int requests = 0;
        Func<string, string, string, byte[]> fetch = (repo, tag, file) =>
        {
            requests++;
            Check(
                repo == "AlbinoPriest/EmberRGB" && tag == "v0.12.0" && file == "EmberRGB-update.json",
                "Wrong public release"
            );
            return UpdateFiles.Encode(candidate);
        };
        Check(
            UpdateFeed.SelectOffer("EmberRGB", new Version(0, 12, 0), host, bytes, fetch) == null
                && requests == 0,
            "Current client requested a manifest"
        );
        var offer = UpdateFeed.SelectOffer("EmberRGB", new Version(0, 0, 0), host, bytes, fetch);
        Check(
            requests == 1 && offer.Manifest.Version == "0.12.0",
            "Expected just the latest stable manifest"
        );
        Check(
            UpdateFeed.ReleaseUrl(offer) == "https://github.com/AlbinoPriest/EmberRGB/releases/tag/v0.12.0",
            "Wrong release link"
        );
        Reject(
            () => UpdateFeed.ReleaseUrl(new UpdateOffer { Repository = offer.Repository, Tag = "../bad" }),
            "Unsafe release URL"
        );
        candidate.Archive = "missing.zip";
        Reject(
            () => UpdateFeed.SelectOffer("EmberRGB", new Version(0, 0, 0), host, bytes, fetch),
            "Missing archive accepted"
        );
        candidate.Archive = "package.zip";
        candidate.Version = "0.12.1";
        Reject(
            () => UpdateFeed.SelectOffer("EmberRGB", new Version(0, 0, 0), host, bytes, fetch),
            "Mismatched tag accepted"
        );
    }

    static void Archive(string payload, string archive, string extra = null)
    {
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            foreach (var file in Directory.GetFiles(payload, "*", SearchOption.AllDirectories))
                zip.CreateEntryFromFile(
                    file,
                    "package/" + file.Substring(payload.Length + 1).Replace('\\', '/')
                );
            if (extra != null)
            {
                using (var writer = new StreamWriter(zip.CreateEntry(extra).Open()))
                    writer.Write("untrusted");
            }
        }
    }

    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--verify-package")
            {
                var release = UpdateFiles.Decode<UpdateManifest>(File.ReadAllBytes(args[1]));
                var version = typeof(UpdateFeed).Assembly.GetName().Version;
                UpdateFiles.Validate(release, "EmberRGB", version);
                Check(release.Version == version.ToString(3), "Unexpected package version");
                var releaseZip = Path.Combine(Path.GetDirectoryName(args[1]), release.Archive);
                var output = Path.Combine(
                    Path.GetTempPath(),
                    "EmberRGB.Package." + Guid.NewGuid().ToString("N")
                );
                try
                {
                    UpdateFiles.Extract(releaseZip, output, release);
                    UpdateFiles.VerifyPayload(output, release);
                    Console.WriteLine("PASS: packaged ZIP verified by the update client.");
                }
                finally
                {
                    if (Directory.Exists(output))
                        Directory.Delete(output, true);
                }
                return 0;
            }
            if (args.Contains("--prepare-live"))
            {
                var offer = UpdateFeed.Find(
                    "EmberRGB",
                    new Version(0, 0, 0),
                    typeof(UpdateFeed).Assembly.GetName().Version
                );
                Check(offer != null, "No published updater release found");
                Console.WriteLine("Verified staged release: " + UpdateFeed.Prepare(offer));
                return 0;
            }
            if (args.Contains("--check-live"))
            {
                Console.WriteLine(
                    "EmberRGB available="
                        + (
                            UpdateFeed.Find(
                                "EmberRGB",
                                new Version(0, 12, 0),
                                typeof(UpdateFeed).Assembly.GetName().Version
                            ) != null
                        )
                );
                Console.WriteLine(
                    "AmbientLite compatible update="
                        + (
                            UpdateFeed.Find(
                                "AmbientLite",
                                new Version(0, 4, 0),
                                typeof(UpdateFeed).Assembly.GetName().Version
                            ) != null
                        )
                );
                return 0;
            }
            string root = Path.Combine(
                Path.GetTempPath(),
                "EmberRGB.UpdateTests." + Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(root);
            CheckCache(root);
            string payload = Path.Combine(root, "original"),
                destination = Path.Combine(root, "installation");
            Directory.CreateDirectory(payload);
            Directory.CreateDirectory(destination);
            var manifest = new UpdateManifest
            {
                Schema = 1,
                Product = "EmberRGB",
                Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3),
                MinimumHost = "0.12.0",
                ControlProtocol = 1,
                Archive = "EmberRGB-0.12.0-preview.zip",
                Sha256 = new string('a', 64),
                Files = new Dictionary<string, string>(),
            };
            foreach (
                string file in new[]
                {
                    "EmberRGB.exe",
                    "EmberRGB.Network.exe",
                    "EmberRGB.Update.exe",
                    "EmberRGB.HomeAssistant.exe",
                    "LICENSE",
                    "THIRD-PARTY-NOTICES.md",
                    "AmbientLite/AmbientLite.exe",
                    "AmbientLite/LICENSE",
                    "AmbientLite/SwooshDrop-LICENSE.txt",
                    "AmbientLite/installed.marker",
                }
            )
            {
                string target = UpdateFiles.Within(payload, file);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (file.EndsWith(".exe"))
                    File.Copy(Assembly.GetExecutingAssembly().Location, target);
                else
                    File.WriteAllText(target, "Fixture " + file);
                manifest.Files[file] = UpdateFiles.Hash(target);
            }
            UpdateFiles.Validate(manifest, "EmberRGB", new Version(0, 12, 0));
            CheckReleaseSelection(manifest);
            var decoded = UpdateFiles.Decode<UpdateManifest>(UpdateFiles.Encode(manifest));
            Check(decoded.Files.Count == manifest.Files.Count, "Manifest hashes lost in JSON round trip");
            foreach (
                string path in new[]
                {
                    "../outside",
                    "/root",
                    "C:/root",
                    "a\\b",
                    "a:b",
                    "a/../b",
                    "a./b",
                    "NUL.txt",
                    "x/COM1",
                    "x/",
                }
            )
                Check(!UpdateFiles.SafeName(path), "Unsafe update path accepted: " + path);
            var incompatible = UpdateFiles.Decode<UpdateManifest>(UpdateFiles.Encode(manifest));
            incompatible.ControlProtocol = 2;
            Reject(
                () => UpdateFiles.Validate(incompatible, "EmberRGB", new Version(0, 12, 0)),
                "Incompatible control protocol accepted"
            );
            incompatible.ControlProtocol = 1;
            incompatible.MinimumHost = "0.13.0";
            Reject(
                () => UpdateFiles.Validate(incompatible, "EmberRGB", new Version(0, 12, 0)),
                "Newer host requirement accepted"
            );
            incompatible.MinimumHost = "0.12.0";
            incompatible.Files["other.exe"] = new string('a', 64);
            Reject(
                () => UpdateFiles.Validate(incompatible, "EmberRGB", new Version(0, 12, 0)),
                "Unlisted executable accepted"
            );
            var legacy = UpdateFiles.Decode<UpdateManifest>(UpdateFiles.Encode(manifest));
            legacy.Version = "0.12.0";
            legacy.Files.Remove("EmberRGB.HomeAssistant.exe");
            UpdateFiles.Validate(legacy, "EmberRGB", new Version(0, 13, 1));
            legacy.Version = "0.13.1";
            Reject(
                () => UpdateFiles.Validate(legacy, "EmberRGB", new Version(0, 13, 1)),
                "New release missing its optional-service payload was accepted"
            );
            const string librePath = "LibreHardwareMonitor/LibreHardwareMonitorLib.dll";
            manifest.Files[librePath] = new string('a', 64);
            Reject(
                () => UpdateFiles.Validate(manifest, "EmberRGB", new Version(0, 12, 0)),
                "Incomplete LibreHardwareMonitor runtime accepted"
            );
            string bundledRuntime = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "LibreHardwareMonitor"
            );
            Directory.CreateDirectory(Path.Combine(payload, "LibreHardwareMonitor"));
            foreach (string file in Directory.GetFiles(bundledRuntime, "*.dll"))
            {
                string relative = "LibreHardwareMonitor/" + Path.GetFileName(file);
                string target = UpdateFiles.Within(payload, relative);
                File.Copy(file, target);
                manifest.Files[relative] = UpdateFiles.Hash(target);
            }
            UpdateFiles.Validate(manifest, "EmberRGB", new Version(0, 12, 0));
            manifest.Files["LibreHardwareMonitor/extra.dll"] = new string('a', 64);
            Reject(
                () => UpdateFiles.Validate(manifest, "EmberRGB", new Version(0, 12, 0)),
                "Unlisted LibreHardwareMonitor assembly accepted"
            );
            manifest.Files.Remove("LibreHardwareMonitor/extra.dll");
            string archive = Path.Combine(root, "valid.zip");
            Archive(payload, archive);
            manifest.Sha256 = UpdateFiles.Hash(archive);
            string extracted = Path.Combine(root, "extracted");
            UpdateFiles.Extract(archive, extracted, manifest);
            UpdateFiles.VerifyPayload(extracted, manifest);
            string settings = Path.Combine(root, "settings.json");
            File.WriteAllText(settings, "Keep user settings");
            UpdateFiles.Apply(extracted, destination, Path.Combine(root, "backup"), manifest);
            Check(
                File.ReadAllText(settings) == "Keep user settings"
                    && UpdateFiles.Hash(Path.Combine(destination, "EmberRGB.exe"))
                        == manifest.Files["EmberRGB.exe"],
                "Validated update failed or changed external settings"
            );
            Check(
                UpdateFiles.Hash(UpdateFiles.Within(destination, librePath)) == manifest.Files[librePath],
                "Update omitted the bundled LibreHardwareMonitor library"
            );
            string newerEngine = Path.Combine(destination, "AmbientLite", "AmbientLite.exe");
            File.Copy(typeof(string).Assembly.Location, newerEngine, true);
            string keptHash = UpdateFiles.Hash(newerEngine);
            Check(
                UpdateFiles.KeepNewerCompanion(extracted, destination),
                "Newer installed engine was not recognized"
            );
            UpdateFiles.Apply(extracted, destination, Path.Combine(root, "preserve-engine"), manifest);
            Check(
                UpdateFiles.Hash(newerEngine) == keptHash,
                "Full app update downgraded the newer companion"
            );
            File.WriteAllText(Path.Combine(destination, "EmberRGB.exe"), "Previous app");
            using (
                var locked = new FileStream(
                    Path.Combine(destination, "LICENSE"),
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.None
                )
            )
            {
                Reject(
                    () => UpdateFiles.Apply(extracted, destination, Path.Combine(root, "rollback"), manifest),
                    "Locked update target did not fail"
                );
            }
            Check(
                File.ReadAllText(Path.Combine(destination, "EmberRGB.exe")) == "Previous app",
                "Failed update did not roll back earlier replacements"
            );
            string bad = Path.Combine(root, "unsafe.zip");
            Archive(payload, bad, "package/../outside.exe");
            manifest.Sha256 = UpdateFiles.Hash(bad);
            Reject(
                () => UpdateFiles.Extract(bad, Path.Combine(root, "unsafe-output"), manifest),
                "Zip traversal was accepted"
            );
            manifest.Sha256 = new string('0', 64);
            Reject(
                () => UpdateFiles.Extract(archive, Path.Combine(root, "corrupt-output"), manifest),
                "Corrupt archive hash was accepted"
            );
            File.WriteAllText(Path.Combine(extracted, "LICENSE"), "changed after download");
            Reject(
                () => UpdateFiles.VerifyPayload(extracted, manifest),
                "Tampered staged payload was accepted"
            );
            Console.WriteLine(
                "PASS: manifest compatibility, required files, SHA-256, traversal/ADS/reserved paths, extracted hashes/version, settings preservation, locked-file rollback and staged tamper rejection. Isolated fixture: "
                    + root
            );
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
