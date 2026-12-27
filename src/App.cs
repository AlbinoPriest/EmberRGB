using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace EmberRGB
{
    public sealed partial class App
    {
        Window window;
        ColourWheel wheel;
        Settings settings;
        ILighting aura;
        readonly Dictionary<AuraZone, CheckBox> zones = new Dictionary<AuraZone, CheckBox>();
        readonly Dictionary<string, CheckBox> deviceChecks = new Dictionary<string, CheckBox>();
        Forms.NotifyIcon tray;
        bool quitting,
            busy,
            sessionConnected,
            showRequested;
        AppActivation activation;
        readonly SemaphoreSlim operation = new SemaphoreSlim(1, 1);
        readonly DispatcherTimer reconnect = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        T Find<T>(string name)
            where T : class
        {
            return window.FindName(name) as T;
        }

        [STAThread]
        public static void Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            if (DisplayWatchdog.TryRun(args))
                return;
            if (args.Contains("--software-rendering"))
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            bool created;
            using (var single = new Mutex(true, "Local\\EmberRGB", out created))
            {
                if (!created)
                {
                    if (args.Contains("--tray") || args.Contains("--startup"))
                        return;
                    if (AppActivation.RequestShow())
                        return;
                    MessageBox.Show("EmberRGB is already running. Open it from the tray.", "EmberRGB");
                    return;
                }
                StartupLog.Write(
                    "Starting "
                        + Assembly.GetExecutingAssembly().Location
                        + "; tray="
                        + args.Contains("--tray")
                );
                try
                {
                    new App().Run(
                        args.Contains("--tray"),
                        !args.Contains("--disconnected"),
                        args.Contains("--startup")
                    );
                }
                catch (Exception e)
                {
                    StartupLog.Write("Startup failed: " + e);
                    if (!args.Contains("--tray") && !args.Contains("--startup"))
                        MessageBox.Show(e.Message, "EmberRGB could not start");
                }
            }
        }

        void Run(bool hidden, bool connect, bool startup = false)
        {
            settings = Settings.Load();
            hidden = hidden || (startup && !settings.ShowDashboardOnStartup);
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(application.Dispatcher)
            );
            application.DispatcherUnhandledException += (s, e) =>
                StartupLog.Write("Unhandled UI failure: " + e.Exception);
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                window = (Window)XamlReader.Load(xaml);
            InitializeAppearance();
            activation = new AppActivation(Show);
            window.Closed += (s, e) => activation.Dispose();
            application.MainWindow = window;
            window.Icon = AppIcon.WindowIcon();
            ConfigureUx();
            ConfigureMouse();
            ConfigureAmbient();
            ConfigureMonitoring();
            ConfigureMonitoringDetails();
            ConfigureSystemSpecs();
            ConfigureDisplays();
            ConfigureHomeAssistant();
            ConfigureScenes();
            ConfigureShell();
            ConfigureHeaderBattery();
            ConfigureAppearance();
            wheel = new ColourWheel();
            Find<ContentControl>("WheelHost").Content = wheel;
            wheel.ColourChanged += c =>
            {
                Find<TextBox>("Hex").Text =
                    "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
                DraftChanged();
            };
            Find<TextBox>("Hex").TextChanged += (s, e) => Preview();
            Find<Slider>("Brightness").ValueChanged += (s, e) =>
            {
                Find<TextBlock>("BrightnessLabel").Text = ((int)e.NewValue) + "%";
                DraftChanged();
            };
            AddColours();
            Find<Button>("ConnectButton").Click += async (s, e) => await Connect(false);
            Find<Button>("ApplyButton").Click += async (s, e) => await Apply(false);
            Find<Button>("SavePreset").Click += (s, e) => SavePreset();
            Find<Button>("LightingNav").Click += async (s, e) =>
            {
                Page(false);
                var current = aura as LightingHub;
                if ((current == null || current.NeedsOpenRgbRefresh) && OpenRgbService.ManagedRegistered())
                    await Connect(false);
            };
            Find<Button>("SettingsNav").Click += (s, e) => Page(true);
            Find<CheckBox>("Restore").IsChecked = settings.Restore;
            Find<CheckBox>("Restore").Click += (s, e) =>
            {
                settings.Restore = Find<CheckBox>("Restore").IsChecked == true;
                SaveSettings();
            };
            Find<CheckBox>("Startup").IsChecked = StartupRegistration.Enabled;
            Find<CheckBox>("Startup").Click += (s, e) =>
            {
                try
                {
                    StartupRegistration.Set(
                        Find<CheckBox>("Startup").IsChecked == true,
                        Assembly.GetExecutingAssembly().Location
                    );
                }
                catch (Exception ex)
                {
                    Find<CheckBox>("Startup").IsChecked = StartupRegistration.Enabled;
                    State("Startup could not be changed", ex.Message);
                }
            };
            RefreshPresets();
            if (settings.Last != null)
                LoadPreset(settings.Last);
            Preview();
            tray = new Forms.NotifyIcon
            {
                Text = "EmberRGB · Lighting",
                Icon = AppIcon.TrayIcon(),
                Visible = true,
            };
            SetupTrayQuick();
            StartupLog.Write("Tray ready");
            window.Closing += (s, e) =>
            {
                if (!quitting)
                {
                    e.Cancel = true;
                    window.Hide();
                }
            };
            window.SourceInitialized += (s, e) =>
            {
                var handle = new WindowInteropHelper(window).Handle;
                NativeChrome.Apply(handle);
                HwndSource.FromHwnd(handle).AddHook(Message);
            };
            ConfigureOpenRgbRecovery();
            reconnect.Tick += async (s, e) =>
            {
                reconnect.Stop();
                if (!operation.Wait(0))
                {
                    reconnect.Start();
                    return;
                }
                operation.Release();
                await Scan();
                if (sessionConnected)
                {
                    if (settings.Restore && settings.Last != null)
                        await Connect(true);
                    else
                        await Connect(false, true);
                }
            };
            window.Loaded += async (s, e) =>
            {
                StartupLog.Write(
                    "Rendering: "
                        + TextOptions.GetTextFormattingMode(window)
                        + "; DPI scale="
                        + VisualTreeHelper.GetDpi(window).DpiScaleX
                );
                var networkStartup = StartSavedNetworkDetails();
                await Scan();
                if (Settings.Warning != null)
                    State("Settings need attention", Settings.Warning);
                if (settings.Restore && settings.Last != null)
                {
                    sessionConnected = true;
                    var restoring = RestoreSavedLighting();
                    if (settings.AmbientOnLaunch)
                        await StartAmbientAtLaunch();
                    await restoring;
                }
                else if (connect)
                    await Connect(false, true);
                if (settings.AmbientOnLaunch && !ambientStartupAttempted)
                    await StartAmbientAtLaunch();
                await networkStartup;
                StartSceneWatching();
                StartupLog.Write(
                    "Startup complete; RGB=" + (aura != null) + "; ambient=" + (ambient != null)
                );
                if (hidden && !showRequested)
                    window.Hide();
                window.Opacity = 1;
                window.ShowActivated = true;
                window.ShowInTaskbar = true;
                if (Environment.GetCommandLineArgs().Contains("--quick-access"))
                    OpenTrayQuick();
            };
            uxReady = true;
            SelectionChanged();
            MonitoringPage();
            if (startup)
                window.ShowActivated = false;
            if (hidden)
            {
                window.Opacity = 0;
                window.ShowActivated = false;
                window.ShowInTaskbar = false;
            }
            window.Show();
            application.Run();
        }

        async Task OnUi(Func<Task> action)
        {
            await window.Dispatcher.InvokeAsync(action).Task.Unwrap();
        }

        void Show()
        {
            window.Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    if (quitting)
                        return;
                    showRequested = true;
                    HideTrayQuick();
                    window.Opacity = 1;
                    window.ShowActivated = true;
                    window.ShowInTaskbar = true;
                    window.Show();
                    window.WindowState = WindowState.Normal;
                    window.Activate();
                })
            );
        }

        void State(string title, string detail)
        {
            Find<TextBlock>("StateTitle").Text = title;
            Find<TextBlock>("StateDetail").Text = detail;
            var hub = aura as LightingHub;
            tray.Text =
                "EmberRGB · "
                + (
                    hub != null ? hub.DeviceSummary
                    : aura != null ? "Lighting connected"
                    : "Lighting disconnected"
                );
            UpdateTrayQuick();
        }

        void SaveSettings()
        {
            try
            {
                settings.Save();
            }
            catch (Exception e)
            {
                State("Settings could not be saved", e.Message);
            }
        }

        IntPtr Message(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            var chrome = ShellHitTest(msg, wParam, lParam, ref handled);
            if (handled)
                return chrome;
            if (msg == 0x7E)
            {
                DisplayChanged();
                QueueAmbientDisplayRecovery();
                AmbientRecoveryEvent();
            }
            if (HandleDisplayShortcut(msg, wParam))
            {
                handled = true;
                return IntPtr.Zero;
            }
            if (
                msg == 0x219
                || (
                    msg == 0x218 && (wParam.ToInt32() == 4 || wParam.ToInt32() == 7 || wParam.ToInt32() == 18)
                )
            )
                InvalidateMouse(msg == 0x219 || wParam.ToInt32() != 4);
            if (msg == 0x218 && wParam.ToInt32() == 4)
            {
                AmbientRecoveryEvent(true);
                lightingSuspended = true;
                openRgbRecoveryTimer.Stop();
                CancelRestore();
                reconnect.Stop();
                Disconnect();
            }
            else if (msg == 0x219 || (msg == 0x218 && (wParam.ToInt32() == 7 || wParam.ToInt32() == 18)))
            {
                AmbientRecoveryEvent();
                lightingSuspended = false;
                ScheduleOpenRgbCheck(3);
                reconnect.Stop();
                reconnect.Start();
            }
            return IntPtr.Zero;
        }

        async void Quit()
        {
            if (quitting || exitDraining)
                return;
            if (displayBusy)
            {
                displayStatus.Text = "Finishing a display change. Wait a moment before quitting.";
                return;
            }
            if (busy || ambientDisplayRecovering)
            {
                State("Finishing a device command", "Wait a moment, then choose Quit again.");
                return;
            }
            exitDraining = true;
            openRgbRecoveryTimer.Stop();
            StopAmbientRecovery();
            StopAmbientDisplayRecovery();
            DisposeDisplays();
            UnregisterDisplayShortcuts();
            await FinishLiveControls();
            await StopSceneWatching();
            headerBatteryTimer.Stop();
            quitting = true;
            CloseMonitoringDetails();
            monitorNetwork.Dispose();
            monitorTimer.Stop();
            placementTimer.Stop();
            HideTrayQuick();
            reconnect.Stop();
            Disconnect();
            await CloseAmbientOwned();
            tray.Visible = false;
            tray.Dispose();
            window.Close();
            Application.Current.Shutdown();
        }
    }
}
