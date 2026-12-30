using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Xml.Serialization;

namespace EmberRGB
{
    public sealed class DisplayShortcut
    {
        public string DisplayId,
            ProfileName,
            Key;
        public bool Hdr;

        public static uint VirtualKey(string key)
        {
            if (key == null || key.Length != 1)
                return 0;
            char c = key[0];
            return c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' ? (uint)c : 0;
        }
    }

    public static class DisplayShortcutStore
    {
        public static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "EmberRGB",
                    "display-shortcuts.xml"
                );
            }
        }

        public static List<DisplayShortcut> Load()
        {
            try
            {
                using (var file = File.OpenRead(FilePath))
                {
                    var list =
                        (List<DisplayShortcut>)
                            new XmlSerializer(typeof(List<DisplayShortcut>)).Deserialize(file);
                    return list.Where(s =>
                            s != null
                            && DisplayShortcut.VirtualKey(s.Key) != 0
                            && !String.IsNullOrEmpty(s.DisplayId)
                        )
                        .Take(32)
                        .ToList();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidOperationException) { }
            return new List<DisplayShortcut>();
        }

        public static void Save(List<DisplayShortcut> items)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string temp = FilePath + ".new";
            using (var file = File.Create(temp))
                new XmlSerializer(typeof(List<DisplayShortcut>)).Serialize(file, items);
            if (File.Exists(FilePath))
                File.Replace(temp, FilePath, null);
            else
                File.Move(temp, FilePath);
        }
    }

    public sealed partial class App
    {
        StackPanel displayShortcutRows;
        StackPanel quickDisplayActions, quickDisplayProfiles;
        DisplayScreen quickPrimaryDisplay;
        TextBlock displayShortcutStatus;
        readonly Dictionary<int, DisplayShortcut> registeredDisplayShortcuts =
            new Dictionary<int, DisplayShortcut>();
        readonly List<string> displayShortcutErrors = new List<string>();

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        void ConfigureDisplayShortcuts(StackPanel body)
        {
            var panel = new StackPanel();
            panel.Children.Add(
                DisplayNote(
                    "Optional Ctrl + Alt shortcuts. Leave unassigned to keep your current shortcuts. Mode changes still need Keep/Revert confirmation."
                )
            );
            displayShortcutRows = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            panel.Children.Add(displayShortcutRows);
            displayShortcutStatus = DisplayNote("");
            panel.Children.Add(displayShortcutStatus);
            body.Children.Add(
                new Expander
                {
                    Header = "Keyboard shortcuts",
                    Content = panel,
                    Margin = new Thickness(0, 2, 0, 14),
                }
            );
            window.SourceInitialized += (s, e) => RegisterDisplayShortcuts();
        }

        void RefreshDisplayShortcuts()
        {
            if (displayShortcutRows == null)
                return;
            var profiles = DisplayProfileStore.Load();
            var saved = DisplayShortcutStore.Load();
            if (
                saved.RemoveAll(s =>
                    !s.Hdr
                    && !profiles.Any(p =>
                        String.Equals(p.DisplayId, s.DisplayId, StringComparison.OrdinalIgnoreCase)
                        && p.Name == s.ProfileName
                    )
                ) > 0
            )
                DisplayShortcutStore.Save(saved);
            RegisterDisplayShortcuts();
            displayShortcutRows.Children.Clear();
            var screen = SelectedDisplay;
            if (screen == null)
                return;
            var actions = DisplayProfileStore
                .Load()
                .Where(p => String.Equals(p.DisplayId, screen.Id, StringComparison.OrdinalIgnoreCase))
                .Select(p => new DisplayShortcut { DisplayId = p.DisplayId, ProfileName = p.Name })
                .ToList();
            if (CanTargetSelection && screen.CanToggleHdr)
                actions.Add(new DisplayShortcut { DisplayId = screen.Id, Hdr = true });
            if (actions.Count == 0)
                displayShortcutRows.Children.Add(DisplayNote("Save a profile to assign its shortcut."));
            foreach (var action in actions)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = DisplayNote(action.Hdr ? "Toggle HDR" : action.ProfileName);
                label.Margin = new Thickness(0, 5, 12, 0);
                row.Children.Add(label);
                var choice = new ComboBox { Width = 146 };
                choice.Items.Add("Not assigned");
                foreach (char key in "1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ")
                    choice.Items.Add("Ctrl + Alt + " + key);
                var current = saved.FirstOrDefault(x => SameDisplayShortcut(x, action));
                choice.SelectedIndex =
                    current == null ? 0 : "1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ".IndexOf(current.Key[0]) + 1;
                System.Windows.Automation.AutomationProperties.SetName(
                    choice,
                    (action.Hdr ? "Toggle HDR" : action.ProfileName) + " shortcut"
                );
                bool updating = false;
                int savedIndex = choice.SelectedIndex;
                choice.SelectionChanged += (s, e) =>
                {
                    if (updating)
                        return;
                    try
                    {
                        var all = DisplayShortcutStore.Load();
                        all.RemoveAll(x => SameDisplayShortcut(x, action));
                        if (choice.SelectedIndex > 0)
                        {
                            action.Key = "1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ"[choice.SelectedIndex - 1]
                                .ToString();
                            if (all.Any(x => x.Key == action.Key))
                            {
                                updating = true;
                                choice.SelectedIndex = savedIndex;
                                updating = false;
                                displayShortcutStatus.Text =
                                    "That shortcut is already assigned in EmberRGB. Choose another key.";
                                return;
                            }
                            all.Add(action);
                        }
                        DisplayShortcutStore.Save(all);
                        savedIndex = choice.SelectedIndex;
                        RegisterDisplayShortcuts();
                    }
                    catch (Exception error)
                    {
                        updating = true;
                        choice.SelectedIndex = savedIndex;
                        updating = false;
                        displayShortcutStatus.Text = "Shortcut could not be saved: " + error.Message;
                    }
                };
                Grid.SetColumn(choice, 1);
                row.Children.Add(choice);
                displayShortcutRows.Children.Add(row);
            }
            RenderDisplayShortcutStatus();
        }

        static bool SameDisplayShortcut(DisplayShortcut a, DisplayShortcut b)
        {
            return String.Equals(a.DisplayId, b.DisplayId, StringComparison.OrdinalIgnoreCase)
                && a.Hdr == b.Hdr
                && (a.Hdr || String.Equals(a.ProfileName, b.ProfileName, StringComparison.Ordinal));
        }

        IntPtr DisplayShortcutHandle
        {
            get
            {
                return trayMessages != null ? trayMessages.Handle
                    : window == null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
            }
        }

        void UnregisterDisplayShortcuts()
        {
            var handle = DisplayShortcutHandle;
            if (handle != IntPtr.Zero)
                foreach (int id in registeredDisplayShortcuts.Keys)
                    UnregisterHotKey(handle, id);
            registeredDisplayShortcuts.Clear();
        }

        void RegisterDisplayShortcuts()
        {
            UnregisterDisplayShortcuts();
            displayShortcutErrors.Clear();
            var handle = DisplayShortcutHandle;
            if (handle == IntPtr.Zero)
                return;
            int id = 0x7200;
            var keys = new HashSet<uint>();
            foreach (var shortcut in DisplayShortcutStore.Load())
            {
                uint key = DisplayShortcut.VirtualKey(shortcut.Key);
                if (key == 0 || !keys.Add(key))
                    continue;
                if (
                    !shortcut.Hdr
                    && !DisplayProfileStore
                        .Load()
                        .Any(p => p.DisplayId == shortcut.DisplayId && p.Name == shortcut.ProfileName)
                )
                    continue;
                if (RegisterHotKey(handle, id, 0x4003, key))
                    registeredDisplayShortcuts.Add(id, shortcut);
                else
                    displayShortcutErrors.Add(
                        "Ctrl + Alt + " + shortcut.Key + " is already in use by another app."
                    );
                id++;
            }
            RenderDisplayShortcutStatus();
        }

        void RenderDisplayShortcutStatus()
        {
            if (displayShortcutStatus != null)
                displayShortcutStatus.Text = String.Join(" ", displayShortcutErrors);
        }

        bool HandleDisplayShortcut(int message, IntPtr parameter)
        {
            if (message != 0x312)
                return false;
            DisplayShortcut shortcut;
            if (!registeredDisplayShortcuts.TryGetValue(parameter.ToInt32(), out shortcut))
                return false;
            (uiDispatcher ?? window.Dispatcher).BeginInvoke(new Action(() => RunDisplayShortcut(shortcut)));
            return true;
        }

        async void RunDisplayShortcut(DisplayShortcut shortcut)
        {
            if (
                quitting
                || exitDraining
                || displayBusy
                || displayReading
                || displayTransaction != null && displayTransaction.Pending
            )
                return;
            OpenMainWindow();
            NavigateAdditionalPage("DisplaysNav", displaysPage);
            await ReadDisplays();
            if (
                quitting
                || exitDraining
                || displayBusy
                || displayReading
                || displayTransaction != null && displayTransaction.Pending
            )
                return;
            var screen = displayInventory.FirstOrDefault(x =>
                String.Equals(x.Id, shortcut.DisplayId, StringComparison.OrdinalIgnoreCase)
            );
            if (screen == null)
            {
                displayStatus.Text =
                    "The display for this shortcut is disconnected. No settings were changed.";
                return;
            }
            displayChoice.SelectedItem = screen;
            if (shortcut.Hdr)
            {
                if (!CanTargetSelection || !screen.CanToggleHdr)
                {
                    displayStatus.Text = "HDR is not available for this display.";
                    return;
                }
                displayHdr.IsChecked = !screen.HdrEnabled.Value;
                await ChangeDisplayHdr();
            }
            else
            {
                var profile = DisplayProfileStore
                    .Load()
                    .FirstOrDefault(p => p.DisplayId == shortcut.DisplayId && p.Name == shortcut.ProfileName);
                if (profile == null)
                {
                    displayStatus.Text = "This profile no longer exists. Choose another shortcut.";
                    return;
                }
                await TryDisplayMode(profile);
            }
        }

        Expander BuildDisplayQuick()
        {
            var panel = new StackPanel();
            quickDisplayActions = new StackPanel();
            panel.Children.Add(quickDisplayActions);
            var hdr = QuickButton(
                "QuickMainHdr",
                "Toggle main-display HDR",
                async () => await ToggleQuickDisplayHdr()
            );
            hdr.HorizontalAlignment = HorizontalAlignment.Left;
            hdr.Margin = new Thickness(0, 0, 0, 12);
            hdr.IsEnabled = false;
            quickDisplayActions.Children.Add(hdr);
            quickDisplayActions.Children.Add(QuickText("Saved display profiles", 12));
            quickDisplayProfiles = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            quickDisplayActions.Children.Add(quickDisplayProfiles);
            var open = QuickButton(
                "QuickDisplaysOpen",
                "Display controls",
                () =>
                {
                    HideTrayQuick();
                    OpenMainWindow();
                    ShowDisplays();
                }
            );
            open.HorizontalAlignment = HorizontalAlignment.Left;
            open.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(open);
            var expander = new Expander
            {
                Header = QuickText("Displays", 13),
                Content = panel,
            };
            System.Windows.Automation.AutomationProperties.SetName(expander, "Displays");
            panel.IsVisibleChanged += async (s, e) =>
            {
                if (panel.IsVisible)
                    await ReadDisplays(true);
            };
            expander.Expanded += (s, e) =>
            {
                quickDisplayProfiles.Children.Clear();
                var profiles = DisplayProfileStore.Load();
                foreach (var profile in profiles)
                {
                    var selected = profile;
                    var button = new Button
                    {
                        Content = profile.Name,
                        Tag = profile,
                        IsEnabled = false,
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Margin = new Thickness(0, 0, 0, 6),
                        Padding = new Thickness(10, 7, 10, 7),
                    };
                    button.Click += (a, b) =>
                    {
                        HideTrayQuick();
                        RunDisplayShortcut(
                            new DisplayShortcut
                            {
                                DisplayId = selected.DisplayId,
                                ProfileName = selected.Name,
                            }
                        );
                    };
                    quickDisplayProfiles.Children.Add(button);
                }
                if (profiles.Count == 0)
                    quickDisplayProfiles.Children.Add(QuickText("Save a profile in Display controls.", 11));
            };
            return expander;
        }

        void SetQuickDisplayCapabilities(List<DisplayScreen> screens, string primary)
        {
            var hdr = Quick<Button>("QuickMainHdr");
            var screen = screens.FirstOrDefault(d =>
                String.Equals(d.DeviceName, primary, StringComparison.OrdinalIgnoreCase));
            bool supported = screen != null && screen.CanTarget(screens) && screen.CanToggleHdr;
            quickPrimaryDisplay = supported ? screen : null;
            hdr.IsEnabled = supported;
            hdr.Content = supported ? "Toggle main-display HDR" : "Main HDR unavailable";
            hdr.ToolTip = null;
            foreach (var button in quickDisplayProfiles.Children.OfType<Button>())
            {
                var profile = (DisplayProfile)button.Tag;
                button.IsEnabled = screens.Any(d => profile.CanApply(d) && d.CanTarget(screens));
            }
        }

        async Task ToggleQuickDisplayHdr()
        {
            if (
                quitting
                || exitDraining
                || displayBusy
                || displayReading
                || displayTransaction != null && displayTransaction.Pending
            )
                return;
            var button = Quick<Button>("QuickMainHdr");
            button.IsEnabled = false;
            displayReading = true;
            DisplayEnabled();
            try
            {
                var screens = await Task.Run(() => displayBackend.Read());
                if (quitting || exitDraining)
                    return;
                string primary = System.Windows.Forms.Screen.PrimaryScreen.DeviceName;
                SetQuickDisplayCapabilities(screens, primary);
                var screen = screens.FirstOrDefault(s =>
                    String.Equals(s.DeviceName, primary, StringComparison.OrdinalIgnoreCase)
                );
                if (
                    screen == null
                    || !screen.CanTarget(screens)
                    || !screen.CanToggleHdr
                )
                    throw new InvalidOperationException(
                        "HDR is unavailable on the main display. Open Display controls for details."
                    );
                displayReading = false;
                string result = await ChangeDisplayHdr(screen, !screen.HdrEnabled.Value);
                var actual = quickPrimaryDisplay;
                if (actual != null && actual.Id == screen.Id)
                    button.Content = "Main HDR: " + (actual.HdrEnabled.Value ? "On" : "Off");
                button.ToolTip = result;
            }
            catch (Exception error)
            {
                button.IsEnabled = false;
                button.Content = "Main HDR unavailable";
                button.ToolTip = error.GetBaseException().Message;
            }
            finally
            {
                displayReading = false;
                displaySync = false;
                DisplayEnabled();
            }
        }
    }
}
