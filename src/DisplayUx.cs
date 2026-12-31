using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace EmberRGB
{
    public sealed partial class App
    {
        ScrollViewer displaysPage;
        ComboBox displayChoice,
            displayModeChoice;
        TextBlock displayStatus,
            displayCurrent,
            displayHdrNote,
            displayCountdown;
        CheckBox displayHdr;
        Button displayTry,
            displayRevert,
            displayRefresh,
            displaySave;
        Border displayConfirm;
        TextBox displayProfileName;
        StackPanel displayProfiles;
        bool displaySync,
            displayBusy,
            displayReading;
        List<DisplayScreen> displayInventory = new List<DisplayScreen>();
        IDisplayBackend displayBackend = new DisplayNative();
        DisplayTransaction displayTransaction;
        readonly DispatcherTimer displayTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250),
        };
        DateTime displayDeadline;
        string displaySelectedId;

        void ConfigureDisplays()
        {
            var body = new StackPanel();
            var header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var intro = new StackPanel();
            intro.Children.Add(DisplayTitle("Displays", 22));
            intro.Children.Add(DisplayNote("Resolution, refresh rate and HDR, in one place."));
            header.Children.Add(intro);
            displayRefresh = new Button
            {
                Content = "Refresh",
                Padding = new Thickness(14, 8, 14, 8),
                VerticalAlignment = VerticalAlignment.Top,
            };
            displayRefresh.Click += async (s, e) => await ReadDisplays();
            Grid.SetColumn(displayRefresh, 1);
            header.Children.Add(displayRefresh);
            body.Children.Add(header);
            var choose = new StackPanel();
            choose.Children.Add(DisplayTitle("Your display", 16));
            displayChoice = new ComboBox
            {
                Margin = new Thickness(0, 12, 0, 8),
                MinWidth = 180,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            displayChoice.SelectionChanged += (s, e) =>
            {
                if (displaySync)
                    return;
                RenderDisplaySelection();
            };
            choose.Children.Add(displayChoice);
            displayCurrent = DisplayNote("Choose a connected display.");
            choose.Children.Add(displayCurrent);
            body.Children.Add(DisplayCard(choose));
            var mode = new StackPanel();
            mode.Children.Add(DisplayTitle("Picture settings", 16));
            mode.Children.Add(DisplayNote("Only modes reported by Windows for this display are listed."));
            displayModeChoice = new ComboBox
            {
                Margin = new Thickness(0, 14, 0, 12),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            mode.Children.Add(displayModeChoice);
            displayTry = new Button
            {
                Content = "Try display mode",
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(16, 9, 16, 9),
            };
            displayTry.Click += async (s, e) => await TryDisplayMode(null);
            displayModeChoice.SelectionChanged += (s, e) =>
            {
                if (!displaySync)
                    DisplayEnabled();
            };
            mode.Children.Add(displayTry);
            displayHdr = new CheckBox { Content = "Use HDR", Margin = new Thickness(0, 22, 0, 3) };
            displayHdr.Click += async (s, e) => await ChangeDisplayHdr();
            mode.Children.Add(displayHdr);
            displayHdrNote = DisplayNote("HDR support is read from Windows.");
            mode.Children.Add(displayHdrNote);
            var about = DisplayNote(
                "Display mode changes need confirmation and revert automatically after 15 seconds. Other screens keep their arrangement. Advanced-colour support alone is not treated as HDR support."
            );
            about.Margin = new Thickness(0, 12, 0, 0);
            mode.Children.Add(
                new Expander
                {
                    Header = "About display changes",
                    Margin = new Thickness(0, 18, 0, 0),
                    Content = about,
                }
            );
            body.Children.Add(DisplayCard(mode));
            var confirmation = new StackPanel();
            displayCountdown = DisplayTitle("Keep this display mode?", 16);
            confirmation.Children.Add(displayCountdown);
            var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var keep = new Button
            {
                Content = "Keep",
                Padding = new Thickness(18, 8, 18, 8),
                Margin = new Thickness(0, 0, 8, 0),
            };
            keep.Click += async (s, e) => await FinishDisplayChange(true);
            displayRevert = new Button { Content = "Revert", Padding = new Thickness(18, 8, 18, 8) };
            displayRevert.Click += async (s, e) => await FinishDisplayChange(false);
            buttons.Children.Add(keep);
            buttons.Children.Add(displayRevert);
            confirmation.Children.Add(buttons);
            displayConfirm = DisplayCard(confirmation);
            displayConfirm.KeyDown += async (s, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Escape)
                    return;
                e.Handled = true;
                await FinishDisplayChange(false);
            };
            displayConfirm.Visibility = Visibility.Collapsed;
            body.Children.Insert(1, displayConfirm);
            var profiles = new StackPanel();
            profiles.Children.Add(DisplayTitle("Saved profiles", 16));
            profiles.Children.Add(
                DisplayNote("Save the current verified mode and HDR setting for this display.")
            );
            displayProfileName = new TextBox
            {
                MaxLength = 40,
                Margin = new Thickness(0, 12, 0, 8),
                ToolTip = "Profile name",
                MinWidth = 140,
            };
            System.Windows.Automation.AutomationProperties.SetName(
                displayProfileName,
                "Display profile name"
            );
            profiles.Children.Add(DisplayNote("Profile name"));
            profiles.Children.Add(displayProfileName);
            displayProfileName.TextChanged += (s, e) => DisplayEnabled();
            displaySave = new Button
            {
                Content = "Save current profile",
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
            };
            displaySave.Click += (s, e) => SaveDisplayProfile();
            profiles.Children.Add(displaySave);
            displayProfiles = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            profiles.Children.Add(displayProfiles);
            body.Children.Add(DisplayCard(profiles));
            ConfigureDisplayShortcuts(body);
            displayStatus = DisplayNote("Display information loads when you open this page.");
            body.Children.Add(displayStatus);
            displaysPage = new ScrollViewer
            {
                Style = (Style)window.FindResource(typeof(ScrollViewer)),
                Content = body,
                Visibility = Visibility.Collapsed,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Grid.SetRow(displaysPage, 1);
            Grid.SetRowSpan(displaysPage, 3);
            Find<Grid>("ContentRoot").Children.Add(displaysPage);
            var nav = Find<Button>("DisplaysNav");
            if (nav != null)
                nav.Click += (s, e) => ShowDisplays();
            displayTimer.Tick += async (s, e) =>
            {
                if (displayTransaction == null || !displayTransaction.Pending)
                {
                    displayTimer.Stop();
                    return;
                }
                int seconds = Math.Max(
                    0,
                    (int)Math.Ceiling((displayDeadline - DateTime.UtcNow).TotalSeconds)
                );
                displayCountdown.Text = "Keep this mode? Reverting in " + seconds + "s";
                if (seconds == 0)
                    await FinishDisplayChange(false);
            };
        }

        TextBlock DisplayTitle(string text, int size)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
            };
        }

        TextBlock DisplayNote(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = (Brush)window.FindResource("MutedBrush"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
            };
        }

        Border DisplayCard(UIElement child)
        {
            return new Border
            {
                Background = ThemeBrush("SurfaceBrush"),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(18),
                Margin = new Thickness(0, 0, 0, 14),
                Child = child,
            };
        }

        async void ShowDisplays()
        {
            NavigateAdditionalPage("DisplaysNav", displaysPage);
            Find<TextBlock>("PageTitle").Text = "Your screens, just how you like them.";
            await ReadDisplays();
        }

        DisplayScreen SelectedDisplay
        {
            get { return displayChoice == null ? null : displayChoice.SelectedItem as DisplayScreen; }
        }

        bool CanTargetSelection
        {
            get { return SelectedDisplay != null && SelectedDisplay.CanTarget(displayChoice.Items.Cast<DisplayScreen>()); }
        }

        async Task ReadDisplays(bool quickOnly = false)
        {
            if (quitting || exitDraining || displayReading || displayBusy
                || (displayTransaction != null && displayTransaction.Pending))
                return;
            displayReading = true;
            DisplayEnabled();
            bool showDetails = window != null && !quickOnly;
            string id = SelectedDisplay == null ? displaySelectedId : SelectedDisplay.Id;
            try
            {
                if (showDetails)
                    displayStatus.Text = "Reading connected displays…";
                var list = await Task.Run(() => displayBackend.Read());
                if (quitting || exitDraining)
                    return;
                if (quickDisplayActions != null && quickDisplayActions.IsVisible)
                    SetQuickDisplayCapabilities(list, System.Windows.Forms.Screen.PrimaryScreen.DeviceName);
                if (window == null || (quickOnly && !displaysPage.IsVisible))
                    return;
                SetDisplayInventory(list, id);
                displayStatus.Text =
                    list.Count == 0
                        ? "No active displays were reported by Windows."
                        : "Display information is up to date. Changes affect only the selected screen.";
            }
            catch (Exception e)
            {
                if (quitting || exitDraining)
                    return;
                var empty = new List<DisplayScreen>();
                if (quickDisplayActions != null && quickWindow != null)
                    SetQuickDisplayCapabilities(empty, null);
                if (window != null)
                {
                    SetDisplayInventory(empty, id);
                    displayStatus.Text = e.GetBaseException().Message;
                }
            }
            finally
            {
                displaySync = false;
                displayReading = false;
                DisplayEnabled();
            }
        }

        void SetDisplayInventory(List<DisplayScreen> screens, string id)
        {
            displayInventory = screens;
            displaySync = true;
            displayChoice.ItemsSource = screens;
            displayChoice.SelectedItem =
                screens.FirstOrDefault(d => String.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? screens.FirstOrDefault();
            displaySync = false;
            RenderDisplaySelection();
        }

        void RenderDisplaySelection()
        {
            var screen = SelectedDisplay;
            displaySync = true;
            if (screen != null)
                displaySelectedId = screen.Id;
            displayChoice.ToolTip = screen == null ? null : screen.ToString();
            displayModeChoice.ItemsSource = screen == null ? new List<DisplayMode>() : screen.Modes;
            displayModeChoice.SelectedItem =
                screen == null ? null : screen.Modes.FirstOrDefault(m => m.Matches(screen.Current));
            displayCurrent.Text = screen == null ? "No display selected." : "Current · " + screen.Current;
            displayHdr.IsChecked = screen == null ? null : screen.HdrEnabled;
            displayHdrNote.Text =
                screen == null ? "Choose a display."
                : !CanTargetSelection ? "Windows cannot address this display independently."
                : screen.HdrSupported == null
                    ? "This Windows version or driver does not expose a separate HDR control."
                : screen.HdrSupported != true ? "HDR is not supported on this display."
                : screen.HdrBlocked ? "HDR is unavailable because of a Windows policy."
                : !screen.HdrEnabled.HasValue ? "Windows did not report the current HDR setting."
                : screen.HdrEnabled == true
                    ? (
                        screen.HdrActive == true
                            ? "HDR is active."
                            : "HDR is requested, but Windows is not currently outputting HDR."
                    )
                : "HDR is off. Switching it may briefly blank the screen.";
            displaySync = false;
            RenderDisplayProfiles();
            DisplayEnabled();
        }

        void DisplayEnabled()
        {
            bool pending = displayTransaction != null && displayTransaction.Pending;
            bool ready = !displayBusy && !displayReading && !pending;
            if (quickDisplayActions != null)
                quickDisplayActions.IsEnabled = ready;
            if (displayChoice == null)
                return;
            bool target = ready && CanTargetSelection;
            displayRefresh.IsEnabled = ready;
            displayChoice.IsEnabled = ready && displayChoice.HasItems;
            displayModeChoice.IsEnabled = target && displayModeChoice.HasItems;
            displayTry.IsEnabled = target && displayModeChoice.SelectedItem != null;
            if (displaySave != null)
                displaySave.IsEnabled =
                    target && !String.IsNullOrWhiteSpace(displayProfileName.Text);
            displayHdr.IsEnabled = target && SelectedDisplay.CanToggleHdr;
            displayProfiles.IsEnabled = ready;
        }

        async Task TryDisplayMode(DisplayProfile profile)
        {
            if (displayBusy || displayReading || (displayTransaction != null && displayTransaction.Pending))
                return;
            var screen = SelectedDisplay;
            var mode =
                profile == null
                    ? displayModeChoice.SelectedItem as DisplayMode
                    : new DisplayMode
                    {
                        Width = profile.Width,
                        Height = profile.Height,
                        Hertz = profile.Hertz,
                    };
            if (screen == null || mode == null)
                return;
            if (!CanTargetSelection || (profile != null && !profile.CanApply(screen)))
            {
                displayStatus.Text = "This display or mode is unavailable. Refresh displays and try again.";
                return;
            }
            displayBusy = true;
            DisplayEnabled();
            Exception failure = null;
            try
            {
                displayTransaction = new DisplayTransaction(displayBackend, DisplayWatchdog.Start);
                await Task.Run(() =>
                {
                    displayTransaction.Begin(screen.Id, mode, true);
                    if (profile != null && profile.Hdr.HasValue)
                        displayTransaction.SetHdr(profile.Hdr.Value);
                    displayTransaction.Arm();
                });
                displayDeadline = DateTime.UtcNow.AddSeconds(15);
                displayCountdown.Text = "Keep this mode? Reverting in 15s";
                displayConfirm.Visibility = Visibility.Visible;
                displaysPage.ScrollToTop();
                if (window.IsActive && displaysPage.IsVisible)
                    displayRevert.Focus();
                displayTimer.Start();
                displayStatus.Text = "Check that the picture looks right, then choose Keep.";
            }
            catch (Exception e)
            {
                failure = e;
            }
            if (failure != null)
            {
                if (displayTransaction != null && displayTransaction.Pending)
                {
                    try
                    {
                        await Task.Run(() => displayTransaction.Revert());
                    }
                    catch (Exception restore)
                    {
                        StartupLog.Write("Display revert: " + restore.Message);
                    }
                }
                displayStatus.Text = failure.GetBaseException().Message;
            }
            QueueAmbientDisplayRecovery();
            displayBusy = false;
            DisplayEnabled();
        }

        async Task FinishDisplayChange(bool keep)
        {
            if (displayBusy || displayTransaction == null || !displayTransaction.Pending)
                return;
            bool restoreFocus = displayConfirm.IsKeyboardFocusWithin;
            displayBusy = true;
            displayTimer.Stop();
            DisplayEnabled();
            string result;
            try
            {
                await Task.Run(() =>
                {
                    if (keep)
                        displayTransaction.Keep();
                    else
                        displayTransaction.Revert();
                });
                displayConfirm.Visibility = Visibility.Collapsed;
                result = keep ? "Display mode kept." : "Previous display settings restored.";
            }
            catch (Exception e)
            {
                result =
                    e.GetBaseException().Message
                    + " The independent rollback guard will also try to restore the previous mode.";
            }
            QueueAmbientDisplayRecovery();
            displayBusy = false;
            DisplayEnabled();
            await ReadDisplays();
            displayStatus.Text = result;
            if (restoreFocus && window.IsActive && displaysPage.IsVisible && !displayConfirm.IsVisible)
                (displayTry.IsEnabled ? displayTry : displayRefresh).Focus();
        }

        async Task ChangeDisplayHdr()
        {
            if (displaySync || displayBusy || displayReading || !CanTargetSelection || !SelectedDisplay.CanToggleHdr
                || (displayTransaction != null && displayTransaction.Pending))
                return;
            await ChangeDisplayHdr(SelectedDisplay, displayHdr.IsChecked == true);
        }

        async Task<string> ChangeDisplayHdr(DisplayScreen screen, bool enabled)
        {
            displayBusy = true;
            DisplayEnabled();
            string result;
            try
            {
                await Task.Run(() =>
                {
                    var backup = displayBackend.Capture();
                    using (var guard = DisplayWatchdog.Start(backup))
                    {
                        try
                        {
                            displayBackend.SetHdr(screen.Id, enabled);
                            guard.Confirm();
                        }
                        catch
                        {
                            displayBackend.Restore(backup);
                            guard.Confirm();
                            throw;
                        }
                    }
                });
                result = enabled
                    ? "HDR preference enabled. Check the status above for active output."
                    : "HDR disabled.";
            }
            catch (Exception e)
            {
                result = e.GetBaseException().Message;
            }
            QueueAmbientDisplayRecovery();
            displayBusy = false;
            await ReadDisplays(window == null);
            DisplayEnabled();
            if (window != null)
                displayStatus.Text = result;
            return result;
        }

        void SaveDisplayProfile()
        {
            var screen = SelectedDisplay;
            if (screen == null)
                return;
            string name = displayProfileName.Text.Trim();
            if (name.Length == 0)
            {
                displayStatus.Text = "Give this profile a name first.";
                displayProfileName.Focus();
                return;
            }
            try
            {
                var profiles = DisplayProfileStore.Load();
                profiles.RemoveAll(p => p.Name == name && p.DisplayId == screen.Id);
                profiles.Add(
                    new DisplayProfile
                    {
                        Name = name,
                        DisplayId = screen.Id,
                        Width = screen.Current.Width,
                        Height = screen.Current.Height,
                        Hertz = screen.Current.Hertz,
                        Hdr = screen.HdrEnabled,
                    }
                );
                DisplayProfileStore.Save(profiles);
                displayProfileName.Clear();
                RenderDisplayProfiles();
                displayStatus.Text = "Profile saved. It will not change displays automatically at startup.";
            }
            catch (Exception e)
            {
                displayStatus.Text = e.GetBaseException().Message;
            }
        }

        void RenderDisplayProfiles()
        {
            RefreshDisplayShortcuts();
            displayProfiles.Children.Clear();
            var screen = SelectedDisplay;
            if (screen == null)
                return;
            var list = DisplayProfileStore
                .Load()
                .Where(p => String.Equals(p.DisplayId, screen.Id, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (list.Count == 0)
            {
                displayProfiles.Children.Add(DisplayNote("No profiles saved for this display yet."));
                return;
            }
            foreach (var profile in list)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var apply = new Button
                {
                    IsEnabled = CanTargetSelection && profile.CanApply(screen),
                    Content =
                        profile.Name
                        + " · "
                        + profile.Width
                        + " × "
                        + profile.Height
                        + " · "
                        + profile.Hertz
                        + " Hz",
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(12, 9, 12, 9),
                };
                apply.Click += async (s, e) => await TryDisplayMode(profile);
                row.Children.Add(apply);
                var remove = new Button
                {
                    Content = "Remove",
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(8, 0, 0, 0),
                    ToolTip = "Remove " + profile.Name,
                };
                remove.Click += (s, e) =>
                {
                    try
                    {
                        var all = DisplayProfileStore.Load();
                        all.RemoveAll(p => p.Name == profile.Name && p.DisplayId == profile.DisplayId);
                        DisplayProfileStore.Save(all);
                        RenderDisplayProfiles();
                    }
                    catch (Exception ex)
                    {
                        displayStatus.Text = ex.Message;
                    }
                };
                Grid.SetColumn(remove, 1);
                row.Children.Add(remove);
                displayProfiles.Children.Add(row);
            }
        }

        void DisplayChanged()
        {
            if (displaysPage != null && displaysPage.IsVisible)
                window.Dispatcher.BeginInvoke(new Action(async () => await ReadDisplays()));
            else if (quickDisplayActions != null && quickDisplayActions.IsVisible)
                (uiDispatcher ?? window.Dispatcher).BeginInvoke(new Action(async () => await ReadDisplays(true)));
        }

        void DisposeDisplays()
        {
            displayTimer.Stop();
            if (displayBusy)
                return;
            if (displayTransaction != null)
                try
                {
                    displayTransaction.Dispose();
                }
                catch (Exception e)
                {
                    StartupLog.Write("Display cleanup rollback: " + e.Message);
                }
        }
    }
}
