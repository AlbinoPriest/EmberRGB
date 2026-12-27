using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed partial class App
    {
        ScrollViewer homeAssistantPage;
        TextBlock haConnection,
            haResult,
            haRustDesk,
            haTopic;
        TextBox haHost,
            haPort,
            haUser;
        PasswordBox haPassword;
        CheckBox haTls,
            haEnabled,
            haShutdown,
            haRemote,
            haForgetPassword;
        Button haSetup,
            haSave,
            haRefresh,
            haCancel,
            haCopy,
            haRepair;
        bool haWorking;
        HomeAssistantStatus haLast;

        void ConfigureHomeAssistant()
        {
            var body = new StackPanel();
            homeAssistantPage = new ScrollViewer
            {
                Content = body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Visibility = Visibility.Collapsed,
            };
            Grid.SetRow(homeAssistantPage, 2);
            Find<Grid>("ContentRoot").Children.Add(homeAssistantPage);
            var intro = new StackPanel();
            intro.Children.Add(HaText("Your PC, connected", 21));
            intro.Children.Add(
                HaText("Power controls from Home Assistant. Remote access through RustDesk.", 12, true)
            );
            haConnection = HaText("Optional integration · not configured", 13);
            haConnection.Margin = new Thickness(0, 16, 0, 0);
            intro.Children.Add(haConnection);
            haResult = HaText(
                "Set up the protected helper when you are ready. Your current integrations stay active.",
                12,
                true
            );
            haResult.TextWrapping = TextWrapping.Wrap;
            haResult.Margin = new Thickness(0, 7, 0, 0);
            intro.Children.Add(haResult);
            var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
            haSetup = HaButton(
                "Set up Home Assistant",
                async () =>
                {
                    await HomeAssistantSetup.InstallAsync();
                    await HaRefresh(true);
                }
            );
            haRefresh = HaButton("Refresh", () => HaRefresh(false));
            actions.Children.Add(haSetup);
            actions.Children.Add(haRefresh);
            intro.Children.Add(actions);
            body.Children.Add(HaCard(intro));
            var controls = new StackPanel();
            controls.Children.Add(HaText("Available actions", 16));
            haShutdown = new CheckBox
            {
                Content = "Allow graceful shutdown",
                Margin = new Thickness(0, 16, 0, 0),
            };
            haRemote = new CheckBox
            {
                Content = "Allow RustDesk preparation",
                Margin = new Thickness(0, 12, 0, 0),
            };
            controls.Children.Add(haShutdown);
            controls.Children.Add(
                HaText("Shutdown gives you 30 seconds to cancel. Apps are not forced closed.", 12, true)
            );
            controls.Children.Add(haRemote);
            haRustDesk = HaText("RustDesk service has not been checked.", 12, true);
            haRustDesk.Margin = new Thickness(0, 8, 0, 0);
            controls.Children.Add(haRustDesk);
            haCancel = HaButton(
                "Cancel pending shutdown",
                async () =>
                {
                    haLast = await Task.Run(
                        () =>
                            HomeAssistantSetup.Call(
                                new HomeAssistantPipeRequest { Operation = "cancel_shutdown" }
                            )
                    );
                    HaRender(false);
                }
            );
            haCancel.Visibility = Visibility.Visible;
            controls.Children.Add(haCancel);
            body.Children.Add(HaCard(controls));
            var advanced = new StackPanel();
            advanced.Children.Add(
                HaText("Use your existing MQTT broker. Passwords stay protected on this PC.", 12, true)
            );
            haHost = HaField(advanced, "Broker host", "");
            haPort = HaField(advanced, "Port", "8883");
            haUser = HaField(advanced, "Username", "");
            advanced.Children.Add(HaText("Password · leave empty to keep the saved password", 12, true));
            haPassword = new PasswordBox
            {
                Style = HaPasswordStyle(),
                Margin = new Thickness(0, 6, 0, 14),
                MaxLength = 512,
                MaxWidth = 420,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 200,
            };
            advanced.Children.Add(haPassword);
            haForgetPassword = new CheckBox
            {
                Content = "Clear the saved password",
                Margin = new Thickness(0, 0, 0, 14),
            };
            haForgetPassword.Click += (s, e) =>
            {
                haPassword.IsEnabled = haForgetPassword.IsChecked != true;
                if (haForgetPassword.IsChecked == true)
                    haPassword.Clear();
            };
            advanced.Children.Add(haForgetPassword);
            haTls = new CheckBox
            {
                Content = "Use TLS with certificate validation",
                IsChecked = true,
                Margin = new Thickness(0, 0, 0, 12),
            };
            advanced.Children.Add(haTls);
            advanced.Children.Add(
                HaText(
                    "Turning TLS off sends broker credentials over the network without encryption. Use only on a trusted private network.",
                    12,
                    true
                )
            );
            haEnabled = new CheckBox
            {
                Content = "Enable this connection",
                Margin = new Thickness(0, 16, 0, 6),
            };
            advanced.Children.Add(haEnabled);
            haSave = HaButton("Save connection", HaSave);
            advanced.Children.Add(haSave);
            haRepair = HaButton(
                "Repair helper installation",
                async () =>
                {
                    await HomeAssistantSetup.InstallAsync();
                    await HaRefresh(true);
                }
            );
            advanced.Children.Add(haRepair);
            var expander = new Expander
            {
                Header = "Connection settings",
                Content = advanced,
                Margin = new Thickness(0, 6, 0, 16),
            };
            body.Children.Add(HaCard(expander));
            var phone = new StackPanel();
            phone.Children.Add(HaText("On your phone", 16));
            phone.Children.Add(
                HaText(
                    "Wake PC → wait until online → prepare RustDesk → open RustDesk on your phone.",
                    12,
                    true
                )
            );
            haTopic = HaText("Your command topic appears after setup.", 12, true);
            haTopic.TextWrapping = TextWrapping.Wrap;
            haTopic.Margin = new Thickness(0, 12, 0, 0);
            phone.Children.Add(haTopic);
            haCopy = HaButton(
                "Copy Home Assistant scripts",
                () =>
                {
                    if (haLast == null || String.IsNullOrEmpty(haLast.Topic))
                        return Task.FromResult(0);
                    Clipboard.SetText(HomeAssistantTemplates.Scripts(haLast.Topic));
                    haResult.Text =
                        "Scripts copied. Add your existing wake action to the remote-access script in Home Assistant.";
                    return Task.FromResult(0);
                }
            );
            phone.Children.Add(haCopy);
            phone.Children.Add(
                HaText(
                    "Wake-on-LAN must be configured in Home Assistant. EmberRGB cannot receive commands while the PC is off. RustDesk authentication and phone connectivity require separate setup.",
                    12,
                    true
                )
            );
            body.Children.Add(HaCard(phone));
            haShutdown.Click += async (s, e) => await HaSavePermissions();
            haRemote.Click += async (s, e) => await HaSavePermissions();
            Find<Button>("HomeAssistantNav").Click += (s, e) => ShowHomeAssistant();
            HaRender(false);
        }

        async void ShowHomeAssistant()
        {
            NavigateAdditionalPage("HomeAssistantNav", homeAssistantPage);
            Find<TextBlock>("PageTitle").Text = "Your PC, connected.";
            if (haWorking)
                return;
            haWorking = true;
            HaEnable();
            try
            {
                await HaRefresh(true);
            }
            finally
            {
                haWorking = false;
                HaEnable();
            }
        }

        TextBlock HaText(string text, int size, bool muted = false)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = muted ? (Brush)window.FindResource("MutedBrush") : window.Foreground,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            };
        }

        Border HaCard(UIElement content)
        {
            return new Border
            {
                Style = (Style)window.FindResource("Card"),
                Child = content,
                Margin = new Thickness(0, 0, 0, 14),
                Padding = new Thickness(20),
            };
        }

        Style HaPasswordStyle()
        {
            var style = new Style(typeof(PasswordBox));
            style.Setters.Add(
                new Setter(Control.ForegroundProperty, new DynamicResourceExtension("TextBrush"))
            );
            style.Setters.Add(
                new Setter(Control.BackgroundProperty, new DynamicResourceExtension("FieldBrush"))
            );
            style.Setters.Add(
                new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("FieldOutlineBrush"))
            );
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 7, 10, 7)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12d));
            style.Setters.Add(
                new Setter(PasswordBox.CaretBrushProperty, new DynamicResourceExtension("AccentBrush"))
            );
            var border = new FrameworkElementFactory(typeof(Border), "Field");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(
                Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty)
            );
            border.SetValue(
                Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty)
            );
            border.SetValue(
                Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty)
            );
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            host.SetValue(UIElement.FocusableProperty, false);
            host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            border.AppendChild(host);
            var template = new ControlTemplate(typeof(PasswordBox)) { VisualTree = border };
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(
                new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("AccentBrush"), "Field")
            );
            template.Triggers.Add(focus);
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .6, "Field"));
            template.Triggers.Add(disabled);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        TextBox HaField(Panel panel, string title, string value)
        {
            panel.Children.Add(HaText(title, 12, true));
            var box = new TextBox
            {
                Text = value,
                MaxLength = 253,
                MaxWidth = 420,
                MinWidth = 200,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 14),
            };
            System.Windows.Automation.AutomationProperties.SetName(box, title);
            panel.Children.Add(box);
            return box;
        }

        Button HaButton(string text, Func<Task> run)
        {
            var button = new Button
            {
                Content = text,
                HorizontalAlignment = HorizontalAlignment.Left,
                FontSize = 12,
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 8, 8, 0),
            };
            button.Click += async (s, e) =>
            {
                if (haWorking)
                    return;
                haWorking = true;
                HaEnable();
                try
                {
                    await run();
                }
                catch (Exception ex)
                {
                    haResult.Text =
                        ex is System.ComponentModel.Win32Exception
                            ? "Setup was not approved or Windows could not start it."
                            : ex.Message;
                }
                finally
                {
                    haWorking = false;
                    HaEnable();
                }
            };
            return button;
        }

        async Task HaRefresh(bool load)
        {
            bool failed = false;
            try
            {
                haLast = await Task.Run(
                    () => HomeAssistantSetup.Call(new HomeAssistantPipeRequest { Operation = "status" })
                );
                HaRender(load);
            }
            catch
            {
                failed = true;
            }
            if (failed)
            {
                haLast = null;
                haConnection.Text = HomeAssistantSetup.Installed
                    ? "Helper unavailable"
                    : "Optional integration · setup required";
                haResult.Text = "Existing HASS.Agent and RustDesk settings have not been changed.";
                haRustDesk.Text = await Task.Run(() => new HomeAssistantWindowsActions().RustDeskStatus());
                HaEnable();
            }
        }

        async Task HaSave()
        {
            int port;
            if (!Int32.TryParse(haPort.Text, out port))
                throw new InvalidOperationException("Enter a valid broker port.");
            var config = new HomeAssistantConfiguration
            {
                Host = haHost.Text.Trim(),
                Port = port,
                Tls = haTls.IsChecked == true,
                Username = haUser.Text,
                Password = haPassword.Password,
                Enabled = haEnabled.IsChecked == true,
                AllowShutdown = haShutdown.IsChecked == true,
                AllowRustDesk = haRemote.IsChecked == true,
            };
            string invalid = config.Validate();
            if (invalid != null)
                throw new InvalidOperationException(invalid);
            bool replacePassword =
                !String.IsNullOrEmpty(config.Password) || haForgetPassword.IsChecked == true;
            HomeAssistantStatus reply;
            try
            {
                reply = await Task.Run(
                    () =>
                        HomeAssistantSetup.Call(
                            new HomeAssistantPipeRequest
                            {
                                Operation = "configure",
                                Configuration = config,
                                ReplacePassword = replacePassword,
                            }
                        )
                );
            }
            catch
            {
                HaUnknownSettings();
                throw;
            }
            haLast = reply;
            if (!reply.RequestSucceeded)
            {
                if (reply.Configuration != null)
                {
                    haShutdown.IsChecked = reply.Configuration.AllowShutdown;
                    haRemote.IsChecked = reply.Configuration.AllowRustDesk;
                }
                throw new InvalidOperationException(reply.Result);
            }
            haPassword.Clear();
            haForgetPassword.IsChecked = false;
            haPassword.IsEnabled = true;
            await HaWaitForConnection();
        }

        void HaUnknownSettings()
        {
            haLast = null;
            haShutdown.IsChecked = haRemote.IsChecked = null;
            haConnection.Text = "Settings status unavailable";
            HaEnable();
        }

        void HaRender(bool load)
        {
            if (haLast != null)
            {
                haConnection.Text = haLast.State;
                haResult.Text = haLast.Result;
                haRustDesk.Text = haLast.RustDesk;
                haTopic.Text = "Command topic · " + haLast.Topic;
                haCancel.Visibility = Visibility.Visible;
                var config = haLast.Configuration;
                if (load && config != null)
                {
                    haHost.Text = config.Host;
                    haPort.Text = config.Port.ToString();
                    haUser.Text = config.Username;
                    haTls.IsChecked = config.Tls;
                    haEnabled.IsChecked = config.Enabled;
                    haShutdown.IsChecked = config.AllowShutdown;
                    haRemote.IsChecked = config.AllowRustDesk;
                    haPassword.Clear();
                }
                haSetup.Content = "Repair helper setup";
                if (HelperNeedsUpdate(haLast.ServiceVersion))
                {
                    haSetup.Content = "Update helper";
                    haResult.Text =
                        "A helper update is available. Choose Update helper to install it with administrator approval. "
                        + haResult.Text;
                }
            }
            HaEnable();
        }

        async Task HaSavePermissions()
        {
            if (haWorking)
                return;
            if (haLast == null || haLast.Configuration == null)
            {
                haResult.Text = "These permissions will be saved when you set up the connection.";
                return;
            }
            var before = haLast.Configuration;
            var changed = HomeAssistantJson.Read<HomeAssistantConfiguration>(HomeAssistantJson.Write(before));
            changed.AllowShutdown = haShutdown.IsChecked == true;
            changed.AllowRustDesk = haRemote.IsChecked == true;
            if (
                changed.AllowShutdown == before.AllowShutdown
                && changed.AllowRustDesk == before.AllowRustDesk
            )
                return;
            haWorking = true;
            HaEnable();
            bool responseKnown = false;
            try
            {
                var reply = await Task.Run(
                    () =>
                        HomeAssistantSetup.Call(
                            new HomeAssistantPipeRequest
                            {
                                Operation = "configure",
                                Configuration = changed,
                                ReplacePassword = false,
                            }
                        )
                );
                haLast = reply;
                responseKnown = true;
                if (
                    !reply.RequestSucceeded
                    || reply.Configuration == null
                    || reply.Configuration.AllowShutdown != changed.AllowShutdown
                    || reply.Configuration.AllowRustDesk != changed.AllowRustDesk
                )
                    throw new InvalidOperationException(
                        reply.Result ?? "The helper did not confirm the permission change."
                    );
                await HaWaitForConnection();
                haResult.Text = "Permissions saved. " + haResult.Text;
            }
            catch (Exception error)
            {
                if (responseKnown && haLast.Configuration != null)
                {
                    haShutdown.IsChecked = haLast.Configuration.AllowShutdown;
                    haRemote.IsChecked = haLast.Configuration.AllowRustDesk;
                }
                else
                {
                    HaUnknownSettings();
                }
                haResult.Text =
                    "Permissions could not be confirmed. Refresh before trying again. " + error.Message;
            }
            finally
            {
                haWorking = false;
                HaEnable();
            }
        }

        async Task HaWaitForConnection()
        {
            bool unavailable = false;
            for (
                int i = 0;
                i < 10
                    && haLast != null
                    && haLast.Configuration != null
                    && haLast.Configuration.Enabled
                    && !haLast.Connected;
                i++
            )
            {
                await Task.Delay(300);
                try
                {
                    haLast = await Task.Run(
                        () => HomeAssistantSetup.Call(new HomeAssistantPipeRequest { Operation = "status" })
                    );
                }
                catch
                {
                    unavailable = true;
                    break;
                }
            }
            HaRender(false);
            if (unavailable)
                haResult.Text =
                    "Settings saved; connection status is temporarily unavailable. Refresh to check it.";
        }

        internal static bool HelperNeedsUpdate(string version)
        {
            Version parsed;
            return !Version.TryParse(version, out parsed) || parsed < new Version(0, 13, 1, 0);
        }

        void HaEnable()
        {
            if (haSetup == null)
                return;
            bool outdated = haLast != null && HelperNeedsUpdate(haLast.ServiceVersion);
            haSetup.Visibility = haLast == null || outdated ? Visibility.Visible : Visibility.Collapsed;
            haRefresh.IsEnabled = !haWorking;
            haSetup.IsEnabled = !haWorking && (haLast == null || !haLast.ShutdownPending);
            haSave.IsEnabled = !outdated && !haWorking && haLast != null;
            haCancel.IsEnabled = !haWorking && haLast != null;
            haCopy.IsEnabled = !haWorking && haLast != null && !String.IsNullOrEmpty(haLast.Topic);
            haShutdown.IsEnabled = haRemote.IsEnabled =
                !outdated && !haWorking && haLast != null && haLast.Configuration != null;
            if (haRepair != null)
            {
                haRepair.Visibility = haLast == null ? Visibility.Collapsed : Visibility.Visible;
                haRepair.IsEnabled = haLast != null && !haWorking && !haLast.ShutdownPending;
            }
        }
    }

    public static class HomeAssistantTemplates
    {
        static string WakeScript()
        {
            return "emberrgb_wake_and_prepare_rustdesk:\n  alias: \"Wake PC & prepare RustDesk\"\n  mode: single\n  sequence:\n    # Replace with your existing verified Wake-on-LAN script.\n    - action: script.replace_with_existing_wake_script\n    # Replace the sensor entity below with the entity discovered for this PC.\n    - wait_template: \"{{ is_state('sensor.replace_with_emberrgb_pc_control', 'Connected') }}\"\n      timeout: \"00:02:00\"\n      continue_on_timeout: false\n    - action: script.emberrgb_prepare_rustdesk\n\n";
        }

        public static string Scripts(string topic)
        {
            if (
                topic == null
                || !System.Text.RegularExpressions.Regex.IsMatch(topic, @"\Aemberrgb/[0-9a-f]{16}\z")
            )
                throw new ArgumentException("Invalid command topic.");
            string head =
                "# Add under script: in configuration.yaml, or paste the individual entries into scripts.yaml.\n# Start with the prepare action; keep HASS.Agent shutdown active until migration is verified.\n";
            return head
                + Script("emberrgb_shutdown_pc", "Shut down PC", "shutdown", topic)
                + Script("emberrgb_cancel_shutdown", "Cancel PC shutdown", "cancel_shutdown", topic)
                + Script("emberrgb_prepare_rustdesk", "Prepare RustDesk", "prepare_remote_access", topic)
                + WakeScript()
                + "\n# For Wake & remote access: first call your existing Wake-on-LAN action,\n# wait for sensor.<your_emberrgb_pc_control_entity> to become Connected,\n# then call script.emberrgb_prepare_rustdesk. Use a bounded timeout (e.g. 120s).\n# Obtain the actual discovered entity_id from Home Assistant; do not assume it.\n";
        }

        static string Script(string id, string alias, string action, string topic)
        {
            string fields =
                action == "shutdown"
                    ? "  fields:\n    confirm_shutdown:\n      name: Confirm shutdown\n      description: Confirm this PC should shut down. You have 30 seconds to cancel.\n      required: true\n      default: false\n      selector:\n        boolean: {}\n"
                    : "";
            string confirmation =
                action == "shutdown"
                    ? "    - condition: template\n      value_template: \"{{ confirm_shutdown | default(false) | bool }}\"\n"
                    : "";
            return id
                + ":\n  alias: \""
                + alias
                + "\"\n  mode: single\n"
                + fields
                + "  sequence:\n"
                + confirmation
                + "    - action: mqtt.publish\n      data:\n        topic: \""
                + topic
                + "/command\"\n        qos: 1\n        retain: false\n        payload: >-\n          {{ {'id': now().strftime('%Y%m%d%H%M%S%f') ~ '_' ~ (range(100000, 199999) | random | string),\n              'action': '"
                + action
                + "',\n              'issued_at': as_timestamp(now()) | int,\n              'expires_at': (as_timestamp(now()) | int) + 30} | to_json }}\n\n";
        }
    }
}
