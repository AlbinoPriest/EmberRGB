using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace EmberRGB
{
    public sealed partial class App
    {
        bool updateWorking;
        UpdateOffer updateOffer;
        string updateStage;

        void ConfigureUpdates()
        {
            Find<Button>("CheckUpdates").Click += async (s, e) => await CheckUpdates();
            Find<Button>("InstallUpdate").Click += async (s, e) => await InstallUpdate();
        }

        Version HostVersion
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return new Version(v.Major, v.Minor, v.Build);
            }
        }

        Version CompanionVersion()
        {
            string file = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "AmbientLite",
                "AmbientLite.exe"
            );
            if (!File.Exists(file))
                return new Version(0, 0, 0);
            var v = new Version(FileVersionInfo.GetVersionInfo(file).FileVersion);
            return new Version(v.Major, v.Minor, v.Build);
        }

        async Task CheckUpdates()
        {
            if (updateWorking || quitting)
                return;
            updateWorking = true;
            updateOffer = null;
            updateStage = null;
            Find<Button>("CheckUpdates").IsEnabled = false;
            Find<Button>("InstallUpdate").Visibility = Visibility.Collapsed;
            var status = Find<TextBlock>("UpdateStatus");
            status.Text = "Checking EmberRGB and compatible AmbientLite releases…";
            try
            {
                Version host = HostVersion,
                    companion = CompanionVersion();
                UpdateOffer offer = null;
                string notice = "";
                try
                {
                    offer = await Task.Run(() =>
                    {
                        UpdateCache.Prune(UpdateFiles.CacheRoot, DateTime.UtcNow);
                        return UpdateFeed.Find("EmberRGB", host, host);
                    });
                }
                catch (Exception e)
                {
                    notice = "EmberRGB check unavailable: " + e.GetBaseException().Message + " ";
                }
                if (offer == null && !UpdateFiles.SetupManaged)
                    try
                    {
                        offer = await Task.Run(() => UpdateFeed.Find("AmbientLite", companion, host));
                    }
                    catch (Exception e)
                    {
                        notice += "AmbientLite check unavailable: " + e.GetBaseException().Message;
                    }
                if (quitting)
                    return;
                updateOffer = offer;
                if (offer == null)
                    status.Text =
                        "Installed: EmberRGB "
                        + host
                        + " · AmbientLite "
                        + companion
                        + ". "
                        + (notice.Length == 0 ? "No newer compatible published updates found." : notice);
                else
                {
                    bool managed = UpdateFiles.SetupManaged;
                    status.Text =
                        offer.Manifest.Product
                        + " "
                        + offer.Manifest.Version
                        + " is available. "
                        + (
                            managed
                                ? "Use the complete EmberRGB setup to upgrade this Windows Installer installation."
                                : "Downloading verifies the package before anything is replaced."
                        )
                        + " "
                        + notice;
                    Find<Button>("InstallUpdate").Content = managed ? "View release" : "Download update";
                    Find<Button>("InstallUpdate").Visibility = Visibility.Visible;
                }
            }
            catch (Exception e)
            {
                if (!quitting)
                    status.Text =
                        "Couldn’t check for updates. "
                        + e.GetBaseException().Message
                        + " Your installed versions are unchanged.";
            }
            finally
            {
                updateWorking = false;
                Find<Button>("CheckUpdates").IsEnabled = true;
            }
        }

        async Task InstallUpdate()
        {
            if (updateWorking || updateOffer == null || quitting)
                return;
            var button = Find<Button>("InstallUpdate");
            var status = Find<TextBlock>("UpdateStatus");
            if (UpdateFiles.SetupManaged)
            {
                // The Windows Installer owns the complete payload including the companion.
                try
                {
                    Process.Start(
                        new ProcessStartInfo(UpdateFeed.ReleaseUrl(updateOffer)) { UseShellExecute = true }
                    );
                }
                catch (Exception e)
                {
                    status.Text = "Could not open the release page. " + e.GetBaseException().Message;
                }
                return;
            }
            if (
                !String.Equals(
                    AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'),
                    UpdateFiles.InstallRoot,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                status.Text =
                    "Install EmberRGB in its standard per-user location before using in-app updates.";
                return;
            }
            if (updateStage != null)
            {
                if (busy)
                {
                    status.Text = "A device command is finishing. Try Restart to update in a moment.";
                    return;
                }
                try
                {
                    string helper = Path.Combine(UpdateFiles.CacheRoot, updateStage, "Updater.exe");
                    using (
                        var ready = new System.Threading.EventWaitHandle(
                            false,
                            System.Threading.EventResetMode.ManualReset,
                            "Local\\EmberRGB.UpdateReady." + updateStage
                        )
                    )
                    {
                        Process.Start(
                            new ProcessStartInfo(helper, updateStage + " " + Process.GetCurrentProcess().Id)
                            {
                                UseShellExecute = false,
                                WorkingDirectory = Path.GetDirectoryName(helper),
                                WindowStyle = ProcessWindowStyle.Hidden,
                            }
                        );
                        if (!await Task.Run(() => ready.WaitOne(5000)))
                            throw new IOException("The update helper did not become ready. Try again.");
                        Quit();
                    }
                }
                catch (Exception e)
                {
                    status.Text = e.GetBaseException().Message;
                }
                return;
            }
            updateWorking = true;
            button.IsEnabled = false;
            Find<Button>("CheckUpdates").IsEnabled = false;
            status.Text =
                "Downloading and verifying "
                + updateOffer.Manifest.Product
                + " "
                + updateOffer.Manifest.Version
                + "…";
            try
            {
                updateStage = await Task.Run(() => UpdateFeed.Prepare(updateOffer));
                status.Text =
                    "Update verified. Restart closes EmberRGB and its bundled AmbientLite, installs the update, then reopens EmberRGB. Your settings are kept.";
                button.Content = "Restart to update";
            }
            catch (Exception e)
            {
                status.Text = "The update was not installed. " + e.GetBaseException().Message;
            }
            finally
            {
                updateWorking = false;
                button.IsEnabled = true;
                Find<Button>("CheckUpdates").IsEnabled = true;
            }
        }
    }
}
