using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB
{
    public sealed partial class App
    {
        readonly DispatcherTimer sceneTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(5),
        };
        readonly SceneGameDetection sceneGames = new SceneGameDetection();
        ScrollViewer scenesPage;
        WrapPanel sceneChoice;
        StackPanel sceneSummary;
        TextBox sceneName;
        TextBlock quickSceneResult,
            sceneStatus,
            sceneHeading,
            sceneLink;
        string sceneFeedback, incompleteSceneFeedback;
        CheckBox sceneSteam;
        Button sceneActivate,
            sceneRemoveLink;
        ComboBox quickScenes;
        Border quickSceneCard;
        SceneProfile selectedScene;
        string activeScene,
            autoScenePath,
            attemptedScenePath,
            detectedGamePath;
        bool scenesStarted,
            sceneTicking,
            sceneOperating;
        DateTime nextSceneCheck;

        void ConfigureScenes()
        {
            if (settings.Scenes == null)
                settings.Scenes = new List<SceneProfile>
                {
                    new SceneProfile { Name = "Desktop" },
                    new SceneProfile { Name = "Gaming" },
                    new SceneProfile { Name = "Evening" },
                };
            var body = new StackPanel();
            body.Children.Add(DisplayTitle("Scenes", 22));
            sceneStatus = DisplayNote(sceneFeedback ?? "Save your current setup and switch to it whenever you want.");
            sceneStatus.Margin = new Thickness(0, 5, 0, 15);
            body.Children.Add(sceneStatus);
            sceneChoice = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            body.Children.Add(sceneChoice);
            var editor = new StackPanel();
            var head = new DockPanel();
            sceneActivate = CreateSceneButton(
                "Activate",
                async () => await ActivateManualScene(selectedScene)
            );
            DockPanel.SetDock(sceneActivate, Dock.Right);
            head.Children.Add(sceneActivate);
            sceneHeading = DisplayTitle("", 18);
            sceneHeading.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(sceneHeading);
            editor.Children.Add(head);
            sceneSummary = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            editor.Children.Add(sceneSummary);
            var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            SceneButton(actions, "Save current settings", async () => await SaveScene(false));
            editor.Children.Add(actions);
            var nameEditor = new StackPanel();
            sceneName = new TextBox { MaxLength = 40, Margin = new Thickness(0, 7, 0, 8) };
            System.Windows.Automation.AutomationProperties.SetName(sceneName, "New scene name");
            nameEditor.Children.Add(sceneName);
            SceneButton(nameEditor, "Save as new", async () => await SaveScene(true));
            editor.Children.Add(
                new Expander
                {
                    Header = "Create a scene",
                    Content = nameEditor,
                    Margin = new Thickness(0, 4, 0, 0),
                }
            );
            body.Children.Add(DisplayCard(editor));
            var rules = new StackPanel();
            rules.Children.Add(DisplayTitle("Game switching", 16));
            var automatic = new CheckBox
            {
                Content = "Switch scenes automatically",
                IsChecked = settings.AutoScenes,
                Margin = new Thickness(0, 10, 0, 0),
            };
            automatic.Click += (s, e) =>
            {
                settings.AutoScenes = automatic.IsChecked == true;
                SaveSettings();
                UpdateSceneTimer();
            };
            rules.Children.Add(automatic);
            sceneSteam = new CheckBox
            {
                Content = "Use this scene for detected Steam games",
                Margin = new Thickness(0, 6, 0, 0),
            };
            sceneSteam.Click += (s, e) =>
            {
                if (selectedScene == null)
                    return;
                if (sceneSteam.IsChecked == true)
                    foreach (var scene in settings.Scenes)
                        scene.AnySteamGame = false;
                selectedScene.AnySteamGame = sceneSteam.IsChecked == true;
                SaveSettings();
                RenderScene();
                UpdateSceneTimer();
            };
            rules.Children.Add(sceneSteam);
            sceneLink = DisplayNote("");
            rules.Children.Add(sceneLink);
            var linkActions = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            SceneButton(linkActions, "Link running Steam game", DetectSceneGame);
            SceneButton(
                linkActions,
                "Browse for an app…",
                () =>
                {
                    LinkScene(true);
                    return Task.FromResult(0);
                }
            );
            sceneRemoveLink = CreateSceneButton(
                "Remove link",
                () =>
                {
                    LinkScene(false);
                    return Task.FromResult(0);
                }
            );
            linkActions.Children.Add(sceneRemoveLink);
            rules.Children.Add(linkActions);
            rules.Children.Add(
                DisplayNote("Linked apps take priority. Previous settings return after the game exits.")
            );
            body.Children.Add(DisplayCard(rules));
            scenesPage = new ScrollViewer
            {
                Content = body,
                Visibility = Visibility.Collapsed,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            Grid.SetRow(scenesPage, 1);
            Grid.SetRowSpan(scenesPage, 3);
            Find<Grid>("ContentRoot").Children.Add(scenesPage);
            additionalPages["ScenesNav"] = scenesPage;
            Find<Button>("ScenesNav").Click += (s, e) =>
            {
                NavigateAdditionalPage("ScenesNav", scenesPage);
                Find<TextBlock>("PageTitle").Text = "Lighting and mouse profiles";
                RenderScene();
            };
            ReloadScenes(settings.Scenes.FirstOrDefault());
        }

        Button CreateSceneButton(string caption, Func<Task> action)
        {
            var button = new Button
            {
                Content = caption,
                Margin = new Thickness(0, 0, 7, 7),
                Padding = new Thickness(12, 6, 12, 6),
            };
            button.Click += async (s, e) =>
            {
                try
                {
                    await action();
                }
                catch (Exception error)
                {
                    SceneFeedback(error.GetBaseException().Message);
                }
            };
            return button;
        }

        void SceneButton(Panel panel, string caption, Func<Task> action)
        {
            panel.Children.Add(CreateSceneButton(caption, action));
        }

        void SceneFeedback(string message)
        {
            sceneFeedback = message;
            if (sceneStatus != null)
                sceneStatus.Text = message;
        }

        void ReloadScenes(SceneProfile profile)
        {
            selectedScene = profile;
            sceneChoice.Children.Clear();
            foreach (var scene in settings.Scenes)
            {
                var option = new RadioButton
                {
                    Content = scene.Name,
                    GroupName = "SceneProfiles",
                    IsChecked = scene == profile,
                    MaxWidth = 210,
                };
                option.Checked += (s, e) =>
                {
                    selectedScene = scene;
                    RenderScene();
                };
                sceneChoice.Children.Add(option);
            }
            RenderScene();
            RefreshQuickScenes();
        }

        void RenderScene()
        {
            if (sceneName == null)
                return;
            var scene = selectedScene;
            sceneHeading.Text = scene == null ? "Saved setup" : scene.Name;
            sceneActivate.IsEnabled = SceneHasValues(scene);
            sceneActivate.Content = scene != null && scene.Name == activeScene ? "Reapply" : "Activate";
            sceneSummary.Children.Clear();
            if (scene != null && SceneHasValues(scene))
            {
                if (scene.Lighting != null && scene.Lighting.Count > 0)
                    SceneDetail(
                        "Device lighting",
                        scene.Lighting.SelectMany(p => p.Zones).Distinct().Count() + " zones"
                    );
                if (scene.AmbientMode != null)
                    SceneDetail(
                        "Ambient lighting",
                        scene.AmbientRunning
                            ? (scene.AmbientMode == "screen" ? "Screen sync" : "Static colour")
                                + " · "
                                + scene.AmbientBrightness
                                + "%"
                            : "Paused"
                    );
                if (scene.Polling > 0)
                    SceneDetail(
                        "Viper V3 Pro",
                        scene.DpiX
                            + (scene.DpiX == scene.DpiY ? "" : "/" + scene.DpiY)
                            + " DPI · "
                            + scene.Polling
                            + " Hz"
                    );
            }
            if (sceneSummary.Children.Count == 0)
                sceneSummary.Children.Add(
                    DisplayNote("Save your current device settings to fill this scene.")
                );
            sceneLink.Text =
                scene == null || String.IsNullOrEmpty(scene.Executable)
                    ? "No app linked."
                    : "Linked to " + Path.GetFileName(scene.Executable);
            sceneRemoveLink.Visibility =
                scene == null || String.IsNullOrEmpty(scene.Executable)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            sceneSteam.IsChecked = scene != null && scene.AnySteamGame;
            sceneSteam.IsEnabled = SceneHasValues(scene);
        }

        void SceneDetail(string label, string value)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var reading = DisplayTitle(value, 12);
            DockPanel.SetDock(reading, Dock.Right);
            row.Children.Add(reading);
            row.Children.Add(DisplayNote(label));
            sceneSummary.Children.Add(row);
        }

        static bool SceneHasValues(SceneProfile scene)
        {
            return scene != null
                && (
                    (scene.Lighting != null && scene.Lighting.Count > 0)
                    || scene.AmbientMode != null
                    || scene.Polling > 0
                );
        }

        void LinkScene(bool link)
        {
            if (selectedScene == null || sceneOperating || sceneTicking)
                return;
            string executable = null;
            if (link)
            {
                var file = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = "Windows apps (*.exe)|*.exe",
                    CheckFileExists = true,
                };
                if (file.ShowDialog(window) != true)
                    return;
                executable = file.FileName;
                if (
                    String.Equals(
                        executable,
                        typeof(App).Assembly.Location,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    throw new ArgumentException("Choose a game or another app.");
            }
            AssignSceneLink(selectedScene, executable);
        }

        async Task DetectSceneGame()
        {
            if (selectedScene == null || sceneOperating || sceneTicking)
                return;
            var scene = selectedScene;
            sceneOperating = true;
            try
            {
                var executable = await Task.Run(() => sceneGames.Detect());
                if (executable == null)
                {
                    SceneFeedback("No running Steam game found. Open the game or browse for its executable.");
                    return;
                }
                AssignSceneLink(scene, executable);
                SceneFeedback("Linked " + Path.GetFileName(executable) + " to " + scene.Name + ".");
            }
            finally
            {
                sceneOperating = false;
            }
        }

        void AssignSceneLink(SceneProfile scene, string executable)
        {
            if (
                executable != null
                && settings.Scenes.Any(s =>
                    s != scene && String.Equals(s.Executable, executable, StringComparison.OrdinalIgnoreCase)
                )
            )
                throw new ArgumentException("That app is already linked to a scene.");
            scene.Executable = executable;
            SaveSettings();
            RenderScene();
            UpdateSceneTimer();
        }

        async Task SaveScene(bool create)
        {
            if (sceneOperating || sceneTicking)
                return;
            var target = selectedScene;
            string name =
                create ? sceneName.Text.Trim()
                : target == null ? ""
                : target.Name;
            if (
                name.Length == 0
                || settings.Scenes.Any(s =>
                    (create || s != target) && String.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)
                )
            )
                throw new ArgumentException("Enter a different scene name.");
            if (create && settings.Scenes.Count >= 24)
                throw new ArgumentException("You can save up to 24 scenes.");
            if (!create && target == null)
                throw new ArgumentException("Choose a scene first.");
            sceneOperating = true;
            try
            {
                await FlushSceneEdits();
                await operation.WaitAsync();
                SceneProfile snapshot;
                try
                {
                    snapshot = await ReadScene(null, null);
                }
                finally
                {
                    operation.Release();
                }
                if (!SceneHasValues(snapshot))
                    throw new IOException(
                        "Connect a lighting device or wake the mouse before saving a scene."
                    );
                snapshot.Name = name;
                if (!create)
                {
                    snapshot.Executable = target.Executable;
                    snapshot.AnySteamGame = target.AnySteamGame;
                    settings.Scenes[settings.Scenes.IndexOf(target)] = snapshot;
                }
                else
                {
                    settings.Scenes.Add(snapshot);
                    sceneName.Clear();
                }
                settings.Save();
                ReloadScenes(snapshot);
                UpdateSceneTimer();
                SceneFeedback("Saved " + name + ". Only settings available during capture were included.");
            }
            finally
            {
                sceneOperating = false;
            }
        }

        async Task FlushSceneEdits()
        {
            await FlushLiveLighting();
            await FlushAmbientLive();
            await FlushMouseChange();
            if (liveLightingEdits.HasChanges || ambientPending != null || mousePending != null)
                throw new IOException("Wait for the current device changes to finish, then try again.");
        }

        async Task<SceneProfile> ReadScene(SceneProfile scope, SceneResult result)
        {
            var snapshot = new SceneProfile { Name = "Previous settings" };
            if (scope == null || (scope.Lighting != null && scope.Lighting.Count > 0))
            {
                var zonesNeeded =
                    scope == null ? null : new HashSet<string>(scope.Lighting.SelectMany(p => p.Zones));
                var available =
                    aura == null ? new HashSet<string>() : new HashSet<string>(aura.Zones.Select(z => z.Key));
                snapshot.Lighting = LightingStateMemory
                    .Saved(settings)
                    .Select(p =>
                        LightingStateMemory.Copy(
                            p,
                            p.Zones.Where(k =>
                                available.Contains(k) && (zonesNeeded == null || zonesNeeded.Contains(k))
                            )
                        )
                    )
                    .Where(p => p.Zones.Count > 0)
                    .ToList();
                if (scope != null)
                    CheckSceneTargets(scope, snapshot, result);
            }
            if ((scope == null && ambient != null) || (scope != null && scope.AmbientMode != null))
            {
                try
                {
                    if (scope != null && ambientMissingMonitor != null)
                        throw new IOException("Reconnect or choose the saved ambient monitor first.");
                    var current = await AmbientCall("status");
                    if (current.Settings == null || String.IsNullOrEmpty(current.Settings.Mode))
                        throw new IOException("No ambient settings to restore.");
                    snapshot.AmbientMode = current.Settings.Mode;
                    snapshot.AmbientColour = current.Settings.Colour;
                    snapshot.AmbientBrightness = current.Settings.Brightness;
                    snapshot.AmbientRunning = current.Running;
                }
                catch (Exception error)
                {
                    if (scope != null)
                        result.Unavailable.Add("Ambient lighting (" + error.GetBaseException().Message + ")");
                }
            }
            if (scope == null || scope.Polling > 0)
            {
                try
                {
                    var state = await Task.Run(() =>
                    {
                        using (var mouse = new RazerMouse())
                            return mouse.ReadState();
                    });
                    snapshot.DpiX = state.DpiX;
                    snapshot.DpiY = state.DpiY;
                    snapshot.Polling = state.Polling;
                    PublishHeaderBattery(state.BatteryRaw, state.ChargeKnown && state.Charging);
                }
                catch (Exception error)
                {
                    if (scope != null)
                        result.Unavailable.Add("Mouse (" + error.GetBaseException().Message + ")");
                }
            }
            return snapshot;
        }

        async Task ApplySceneParts(SceneProfile scene, SceneResult result, SceneProfile snapshot = null)
        {
            // Activation may only write targets whose previous state was captured.
            var lighting = scene.Lighting;
            if (snapshot != null && lighting != null && lighting.Count > 0)
            {
                var ready = new HashSet<string>(snapshot.Lighting.SelectMany(p => p.Zones));
                lighting = SceneResult.Filter(lighting, ready.Contains);
            }
            if (lighting != null && lighting.Count > 0)
            {
                var restore = new LightingRestore(lighting);
                if (aura != null)
                    await restore.ApplyAvailable(aura, () => quitting);
                foreach (string key in lighting.SelectMany(p => p.Zones).Distinct())
                {
                    var label = SceneZoneLabel(key);
                    string error = restore.FailureFor(key);
                    if (restore.AppliedTo(key))
                    {
                        result.AppliedZones.Add(key);
                        result.Applied.Add(label);
                    }
                    else if (error != null)
                        result.Failed.Add(label + " (" + error + ")");
                    else
                        result.Unavailable.Add(label);
                }
            }
            if (scene.AmbientMode != null && (snapshot == null || snapshot.AmbientMode != null))
            {
                try
                {
                    if (ambientMissingMonitor != null)
                        throw new IOException("Reconnect or choose the saved ambient monitor first.");
                    var current = await AmbientCall("status");
                    var options = Wire.Decode<Options>(Wire.Encode(current.Settings));
                    options.Mode = scene.AmbientMode;
                    options.Colour = scene.AmbientColour;
                    options.Brightness = scene.AmbientBrightness;
                    if (!Wire.Encode(options).SequenceEqual(Wire.Encode(current.Settings)))
                        current = await AmbientMonitorCall("apply", current, options);
                    if (current.Running != scene.AmbientRunning)
                        current = await AmbientReady(
                            await AmbientMonitorCall(scene.AmbientRunning ? "start" : "pause", current)
                        );
                    RenderAmbient(current);
                    if (current.Running != scene.AmbientRunning || current.Transitioning)
                        throw new IOException("Ambient playback could not be confirmed.");
                    if (current.Settings.Mode != scene.AmbientMode
                        || current.Settings.Brightness != scene.AmbientBrightness
                        || !String.Equals(current.Settings.Colour, scene.AmbientColour, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Ambient settings could not be confirmed.");
                    AmbientUserIntent(scene.AmbientRunning ? "start" : "pause");
                    result.AmbientApplied = true;
                    result.Applied.Add("Ambient lighting");
                }
                catch (Exception e)
                {
                    result.Failed.Add("Ambient lighting (" + e.GetBaseException().Message + ")");
                }
            }
            if (scene.Polling > 0 && (snapshot == null || snapshot.Polling > 0))
            {
                try
                {
                    int generation = mouseGeneration;
                    var state = await Task.Run(() =>
                    {
                        using (var mouse = new RazerMouse())
                        {
                            var before = mouse.ReadState();
                            if (before.DpiX != scene.DpiX || before.DpiY != scene.DpiY)
                                mouse.SetDpi(scene.DpiX, scene.DpiY);
                            if (before.Polling != scene.Polling)
                                mouse.SetPolling(scene.Polling);
                            return mouse.ReadState();
                        }
                    });
                    if (generation != mouseGeneration || state.DpiX != scene.DpiX
                        || state.DpiY != scene.DpiY || state.Polling != scene.Polling)
                        throw new IOException("Mouse settings could not be confirmed.");
                    RenderMouse(state);
                    result.MouseApplied = true;
                    result.Applied.Add("Mouse");
                }
                catch (Exception e)
                {
                    result.Failed.Add("Mouse (" + e.GetBaseException().Message + ")");
                }
            }
        }

        async Task ActivateManualScene(SceneProfile scene)
        {
            if (sceneOperating || sceneTicking || exitDraining)
                return;
            if (!SceneHasValues(scene))
                throw new ArgumentException("Save current settings to this scene first.");
            sceneOperating = true;
            try
            {
                await FlushSceneEdits();
                await operation.WaitAsync();
                try
                {
                    busy = true;
                    SelectionChanged();
                    await RestoreSceneUnderLock();
                    await ActivateSceneUnderLock(scene, false);
                }
                finally
                {
                    busy = false;
                    operation.Release();
                    SelectionChanged();
                    AmbientDraft();
                    MouseDraft();
                }
            }
            finally
            {
                sceneOperating = false;
                UpdateSceneTimer();
            }
        }

        async Task ActivateSceneUnderLock(SceneProfile scene, bool automatic, string path = null)
        {
            var result = new SceneResult();
            var snapshot = await ReadScene(scene, result);
            if (!SceneHasValues(snapshot))
            {
                ReportSceneResult(scene, result, path);
                return;
            }
            settings.PendingSceneRestore = snapshot;
            try
            {
                settings.Save();
            }
            catch
            {
                settings.PendingSceneRestore = null;
                throw;
            }
            Exception failure = null;
            try
            {
                CancelRestore();
                await ApplySceneParts(scene, result, snapshot);
                if (!automatic)
                {
                    RememberSceneResult(scene, snapshot, result);
                    settings.Save();
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
            if (failure != null)
            {
                settings.PendingSceneRestore = snapshot;
                if (!automatic && snapshot.Lighting != null)
                    foreach (var preset in snapshot.Lighting)
                        LightingStateMemory.Remember(settings, preset);
                try
                {
                    await RestoreSceneUnderLock();
                }
                catch (Exception rollback)
                {
                    throw new IOException(
                        failure.Message + " Previous settings will be retried. " + rollback.Message,
                        failure
                    );
                }
                throw new IOException(failure.Message, failure);
            }
            ReportSceneResult(scene, result, path);
        }

        void ReportSceneResult(SceneProfile scene, SceneResult result, string path = null)
        {
            activeScene = result.Complete ? scene.Name : null;
            var message = result.Describe(path == null ? scene.Name : scene.Name + " · " + Path.GetFileName(path));
            if (!result.Complete)
                message += Environment.NewLine + "Run the scene again when the devices are ready.";
            SceneFeedback(message);
            incompleteSceneFeedback = result.Complete ? null : message;
            RenderScene();
            RefreshQuickScenes();
        }

        async Task RestoreSceneUnderLock()
        {
            var snapshot = settings.PendingSceneRestore;
            if (snapshot == null)
                return;
            var result = new SceneResult();
            await ApplySceneParts(snapshot, result);
            if (!result.Complete)
            {
                if (result.Applied.Count != 0)
                {
                    settings.PendingSceneRestore = result.Remaining(snapshot);
                    settings.Save();
                }
                throw new IOException(result.Describe("Restoring previous settings"));
            }
            settings.PendingSceneRestore = null;
            try
            {
                settings.Save();
            }
            catch
            {
                settings.PendingSceneRestore = snapshot;
                throw;
            }
            autoScenePath = null;
            activeScene = null;
            SceneFeedback("Previous settings restored.");
            incompleteSceneFeedback = null;
            RenderScene();
            RefreshQuickScenes();
        }

        void StartSceneWatching()
        {
            if (scenesStarted)
                return;
            sceneTimer.Tick += async (s, e) => await WatchScenes();
            scenesStarted = true;
            UpdateSceneTimer();
        }

        void UpdateSceneTimer()
        {
            if (
                scenesStarted
                && !exitDraining
                && (
                    settings.PendingSceneRestore != null
                    || settings.AutoScenes
                        && settings.Scenes.Any(s =>
                            SceneHasValues(s) && (s.AnySteamGame || !String.IsNullOrEmpty(s.Executable))
                        )
                )
            )
                sceneTimer.Start();
            else
                sceneTimer.Stop();
        }

        static bool SceneAppRunning(string executable)
        {
            var matches = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
            try
            {
                foreach (var process in matches)
                {
                    try
                    {
                        if (
                            String.Equals(
                                process.MainModule.FileName,
                                executable,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                            return true;
                    }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                }
                return false;
            }
            finally
            {
                foreach (var process in matches)
                    process.Dispose();
            }
        }

        async Task WatchScenes()
        {
            if (
                sceneTicking
                || sceneOperating
                || exitDraining
                || busy
                || displayBusy
                || ambientDisplayRecovering
                || restoringLighting
                || lightingSuspended
                || ambientSuspended
                || DateTime.UtcNow < nextSceneCheck
                || liveLightingEdits.HasChanges
                || mousePending != null
                || ambientPending != null
            )
                return;
            sceneTicking = true;
            try
            {
                var eligible = settings.AutoScenes
                    ? settings.Scenes.Where(SceneHasValues).ToArray()
                    : new SceneProfile[0];
                var linked = eligible.Where(s => !String.IsNullOrEmpty(s.Executable)).ToArray();
                var steamScene = eligible.FirstOrDefault(s => s.AnySteamGame);
                string running = autoScenePath;
                string previousGame = detectedGamePath;
                var explicitMatch = await Task.Run(
                    () =>
                        linked.FirstOrDefault(s => s.Executable == running && SceneAppRunning(s.Executable))
                        ?? linked.FirstOrDefault(s =>
                            s.Executable != running && SceneAppRunning(s.Executable)
                        )
                );
                string detected = null;
                if (explicitMatch == null && steamScene != null)
                    detected = await Task.Run(
                        () =>
                            previousGame != null && SceneAppRunning(previousGame)
                                ? previousGame
                                : sceneGames.Detect()
                    );
                detectedGamePath = detected;
                var target = explicitMatch ?? (detected == null ? null : steamScene);
                string path = explicitMatch == null ? detected : explicitMatch.Executable;
                if (target == null)
                    attemptedScenePath = null;
                bool restore =
                    settings.PendingSceneRestore != null
                    && !String.Equals(path, autoScenePath, StringComparison.OrdinalIgnoreCase);
                // A saved recovery record without an associated app is from an interrupted session.
                restore |= settings.PendingSceneRestore != null && autoScenePath == null;
                bool activate =
                    target != null
                    && !String.Equals(path, attemptedScenePath, StringComparison.OrdinalIgnoreCase);
                if (!restore && !activate)
                    return;
                if (exitDraining || !await operation.WaitAsync(0))
                    return;
                try
                {
                    busy = true;
                    if (restore)
                        await RestoreSceneUnderLock();
                    if (activate)
                    {
                        attemptedScenePath = path;
                        await ActivateSceneUnderLock(target, true, path);
                        autoScenePath = path;
                    }
                }
                finally
                {
                    busy = false;
                    operation.Release();
                    SelectionChanged();
                    AmbientDraft();
                    MouseDraft();
                }
            }
            catch (Exception e)
            {
                nextSceneCheck = DateTime.UtcNow.AddSeconds(10);
                SceneFeedback("Scene switch: " + e.GetBaseException().Message);
            }
            finally
            {
                sceneTicking = false;
                UpdateSceneTimer();
            }
        }

        async Task StopSceneWatching()
        {
            sceneTimer.Stop();
            if (settings.PendingSceneRestore == null)
                return;
            await operation.WaitAsync();
            try
            {
                await RestoreSceneUnderLock();
            }
            catch (Exception e)
            {
                StartupLog.Write("Scene restoration deferred: " + e.GetBaseException().Message);
            }
            finally
            {
                operation.Release();
            }
        }

        void RefreshQuickScenes()
        {
            UpdateDashboardSceneHeader();
            if (quickScenes == null)
                return;
            quickSceneResult.Text = incompleteSceneFeedback ?? "";
            quickSceneResult.Visibility = incompleteSceneFeedback == null ? Visibility.Collapsed : Visibility.Visible;
            var available = (settings.Scenes ?? Enumerable.Empty<SceneProfile>()).Where(SceneHasValues).ToList();
            // The picker briefly has no selection while its items are replaced.
            quickScenes.SelectionChanged -= QuickSceneSelectionChanged;
            try
            {
                quickScenes.Items.Clear();
                quickSceneSetup.Visibility = available.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (available.Count != 0)
                {
                    var active = available.FirstOrDefault(scene => scene.Name == activeScene);
                    if (active == null)
                    {
                        var prompt = new ComboBoxItem { Content = "Choose a scene", IsEnabled = false };
                        quickScenes.Items.Add(prompt);
                        quickScenes.SelectedItem = prompt;
                    }
                    foreach (var scene in available)
                    {
                        bool current = Object.ReferenceEquals(scene, active);
                        var item = new ComboBoxItem
                        {
                            Content = scene.Name + (current ? " ✓" : ""),
                            Tag = scene,
                            ToolTip = scene.Name,
                        };
                        quickScenes.Items.Add(item);
                        if (current)
                            quickScenes.SelectedItem = item;
                    }
                }
            }
            finally
            {
                quickScenes.SelectionChanged += QuickSceneSelectionChanged;
            }
            RebuildQuickSceneArtwork();
            UpdateQuickSceneAction();
        }

        void QuickSceneSelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            UpdateQuickSceneAction();
        }

        void UpdateQuickSceneAction()
        {
            var run = Quick<Button>("QuickSceneRun");
            if (run == null)
                return;
            quickScenes.IsEnabled = !busy && !sceneOperating;
            var selection = quickScenes.SelectedItem as ComboBoxItem;
            run.IsEnabled = quickScenes.IsEnabled && selection != null && selection.Tag is SceneProfile;
            UpdateQuickSceneArtwork();
        }

        async Task RunQuickScene()
        {
            var item = quickScenes.SelectedItem as ComboBoxItem;
            var scene = item == null ? null : item.Tag as SceneProfile;
            if (scene == null || busy || sceneOperating)
                return;
            quickScenes.IsEnabled = false;
            Quick<Button>("QuickSceneRun").IsEnabled = false;
            try
            {
                await ActivateManualScene(scene);
            }
            catch (Exception error)
            {
                State("Couldn't apply the scene", error.GetBaseException().Message);
            }
            finally
            {
                RefreshQuickScenes();
            }
        }
    }
}
