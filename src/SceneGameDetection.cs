using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace EmberRGB
{
    internal sealed class SceneGameDetection
    {
        delegate bool WindowVisitor(IntPtr window, IntPtr context);

        [DllImport("user32.dll")]
        static extern bool EnumWindows(WindowVisitor visit, IntPtr context);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr window, out int id);

        [DllImport("user32.dll")]
        static extern int GetWindowTextLength(IntPtr window);

        string[] libraries = new string[0];
        DateTime refreshAt;
        static readonly Regex LibraryPath = new Regex(
            @"""(?:path|\d+)""\s+""([^""]+)""",
            RegexOptions.IgnoreCase
        );

        // Query libraries only when detection is requested. Executable paths are read
        // only for apps with visible, titled windows on the current desktop.
        internal string Detect()
        {
            if (DateTime.UtcNow >= refreshAt)
            {
                libraries = ReadSteamLibraries();
                refreshAt = DateTime.UtcNow.AddMinutes(5);
            }
            if (libraries.Length == 0)
                return null;
            var visited = new HashSet<int>();
            string match = null;
            EnumWindows(
                (window, context) =>
                {
                    if (!IsWindowVisible(window) || GetWindowTextLength(window) == 0)
                        return true;
                    int id;
                    GetWindowThreadProcessId(window, out id);
                    if (id == 0 || !visited.Add(id))
                        return true;
                    try
                    {
                        using (var process = Process.GetProcessById(id))
                        {
                            var module = process.MainModule;
                            if (module != null && IsSteamGamePath(module.FileName, libraries))
                            {
                                match = module.FileName;
                                return false;
                            }
                        }
                    }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                    return true;
                },
                IntPtr.Zero
            );
            return match;
        }

        internal static bool IsSteamGamePath(string executable, IEnumerable<string> roots)
        {
            if (String.IsNullOrWhiteSpace(executable))
                return false;
            string name = Path.GetFileNameWithoutExtension(executable);
            if (
                name.IndexOf("crash", StringComparison.OrdinalIgnoreCase) >= 0
                || name.EndsWith("launcher", StringComparison.OrdinalIgnoreCase)
                || name.Equals("unins000", StringComparison.OrdinalIgnoreCase)
            )
                return false;
            foreach (string root in roots)
            {
                if (
                    executable.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    && executable.IndexOf(Path.DirectorySeparatorChar, root.Length) > root.Length
                )
                    return true;
            }
            return false;
        }

        static string[] ReadSteamLibraries()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var user = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    var steam = user == null ? null : user.GetValue("SteamPath") as string;
                    if (String.IsNullOrWhiteSpace(steam))
                        return new string[0];
                    AddLibrary(roots, steam);
                    var manifest = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(manifest) && new FileInfo(manifest).Length < 1024 * 1024)
                        foreach (Match entry in LibraryPath.Matches(File.ReadAllText(manifest)))
                        {
                            var path = entry.Groups[1].Value.Replace(@"\\", @"\");
                            if (path.Length >= 3 && Path.IsPathRooted(path))
                                AddLibrary(roots, path);
                        }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            var result = new string[roots.Count];
            roots.CopyTo(result);
            return result;
        }

        static void AddLibrary(HashSet<string> roots, string path)
        {
            try
            {
                roots.Add(
                    Path.GetFullPath(Path.Combine(path, "steamapps", "common")) + Path.DirectorySeparatorChar
                );
            }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (PathTooLongException) { }
        }
    }
}
