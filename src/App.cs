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
            startupServicesStarted;
        Dispatcher uiDispatcher;
        HwndSource trayMessages;
        string stateTitle, stateDetail;
        AppActivation activation;
        readonly SemaphoreSlim operation = new SemaphoreSlim(1, 1);
        readonly DispatcherTimer reconnect = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        T Find<T>(string name)
            where T : class
        {
            return window == null ? null : window.FindName(name) as T;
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
            uiDispatcher = application.Dispatcher;
            activation = new AppActivation(Show);
            application.Exit += (s, e) => activation.Dispose();
            if (!hidden)
                CreateMainWindow();
            tray = new Forms.NotifyIcon
            {
                Text = "EmberRGB · Lighting",
                Icon = AppIcon.TrayIcon(),
                Visible = true,
            };
            SetupTrayQuick();
            ConfigureOpenRgbRecovery();
            StartupLog.Write("Tray ready");
            if (hidden)
            {
                trayMessages = new HwndSource(new HwndSourceParameters("EmberRGB tray messages")
                {
                    WindowStyle = 0,
                    Width = 1,
                    Height = 1,
                });
                trayMessages.AddHook(Message);
                RegisterDisplayShortcuts();
                uiDispatcher.BeginInvoke(new Action(async () => await StartServices(connect)));
            }
            else
            {
                window.ShowActivated = !startup;
                window.Loaded += async (s, e) => await StartServices(connect);
                window.Show();
            }
            application.Run();
        }

        void CreateMainWindow()
        {
            if (window != null)
                return;
            CloseTrayMessages();
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ember.UI"))
                window = (Window)XamlReader.Load(xaml);
            if (trayResources != null)
                window.Resources = trayResources;
            else
                InitializeAppearance();
            Application.Current.MainWindow = window;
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
            var initialDraft = trayLightingDraft ?? settings.Last;
            bool wasOff = draftOff;
            var priorSelection = lightingSelection;
            if (initialDraft != null)
                LoadPreset(initialDraft);
            if (trayLightingDraft != null)
                draftOff = wasOff;
            lightingSelection = priorSelection ?? (settings.Last == null ? null : settings.Last.Zones);
            Preview();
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
            uxReady = true;
            if (aura != null)
            {
                RenderDevices(lightingSelection);
                UpdateOpenRgbStatus(aura as LightingHub);
                RenderLightingDiagnostics(aura as LightingHub);
            }
            else
                EmptyDevices();
            string lastAmbientDetail = ambientDetail;
            if (ambient != null)
                RenderAmbient(ambient);
            if (ambientMissingMonitor != null)
                ShowMissingAmbientMonitor(ambientMissingMonitor);
            if (lastAmbientDetail != null)
                SetAmbientDetail(lastAmbientDetail);
            if (mouseState != null)
                RenderMouse(mouseState);
            if (stateTitle != null)
                State(stateTitle, stateDetail);
            SelectionChanged();
            MonitoringPage();
        }

        async Task StartServices(bool connect)
        {
            if (startupServicesStarted || quitting || exitDraining)
                return;
            startupServicesStarted = true;
            var networkStartup = StartSavedNetworkDetails();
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
            if (!quitting && !exitDraining && settings.AmbientOnLaunch && !ambientStartupAttempted)
                await StartAmbientAtLaunch();
            await networkStartup;
            if (quitting || exitDraining)
                return;
            StartSceneWatching();
            StartupLog.Write("Startup complete; RGB=" + (aura != null) + "; ambient=" + (ambient != null));
            if (Environment.GetCommandLineArgs().Contains("--quick-access"))
                OpenTrayQuick();
        }

        void CloseTrayMessages()
        {
            if (trayMessages == null)
                return;
            UnregisterDisplayShortcuts();
            trayMessages.Dispose();
            trayMessages = null;
        }

        void Show()
        {
            (uiDispatcher ?? window.Dispatcher).BeginInvoke(new Action(OpenMainWindow));
        }

        void OpenMainWindow()
        {
            if (quitting || exitDraining)
                return;
            HideTrayQuick();
            CreateMainWindow();
            window.ShowActivated = true;
            window.ShowInTaskbar = true;
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        }

        void State(string title, string detail)
        {
            stateTitle = title;
            stateDetail = detail;
            if (window != null)
            {
                Find<TextBlock>("StateTitle").Text = title;
                Find<TextBlock>("StateDetail").Text = detail;
            }
            var hub = aura as LightingHub;
            if (tray != null)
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
            if (window != null)
            {
                var chrome = ShellHitTest(msg, wParam, lParam, ref handled);
                if (handled)
                    return chrome;
            }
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
            if (msg == 0x219 || msg == 0x218)
                HandleDeviceBroadcast(msg, unchecked((int)wParam.ToInt64()));
            return IntPtr.Zero;
        }

        async void Quit()
        {
            if (quitting || exitDraining)
                return;
            if (displayBusy)
            {
                if (displayStatus != null)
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
            CloseTrayMessages();
            quickClickDelay.Stop();
            if (quickWindow != null)
                quickWindow.Close();
            if (window != null)
                window.Close();
            Application.Current.Shutdown();
        }
    }
}
