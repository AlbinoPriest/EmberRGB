using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using EmberRGB;

class StartupSettingsTests
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static Settings Read(string json)
    {
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            return (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(stream);
    }

    static int Main()
    {
        try
        {
            Check(
                !new Settings().SidebarExpanded.HasValue
                    && Read("{\"Presets\":[],\"SidebarExpanded\":true}").SidebarExpanded == true,
                "Sidebar preference must preserve manual choice and adaptive legacy default"
            );
            Check(!new Settings().AppNetworkEnabled, "Network setup must be explicit");
            Check(
                Read("{\"Presets\":[],\"AppNetworkEnabled\":true}").AppNetworkEnabled,
                "Remember enabled app traffic after restart"
            );
            Check(
                new Settings().LibreSensorCatalog
                    && Read("{\"DisableHwInfoSensors\":false}").LibreSensorCatalog,
                "Fresh and migrated settings enable bundled sensors"
            );
            Check(
                !Read("{\"LibreSensorCatalog\":false}").LibreSensorCatalog,
                "An explicit catalogue opt-out still applies"
            );
            Check(!new Settings().AmbientOnLaunch, "Fresh installation starts only the dashboard");
            var s = Read("{\"Presets\":[],\"AmbientOnLaunch\":false,\"Restore\":true}");
            Check(
                s.AmbientOnLaunch && s.AmbientLaunchConfigured && s.Restore,
                "Older preview's unconfigured launch flag migrates without changing RGB restore"
            );
            s = Read(
                "{\"Presets\":[],\"AmbientOnLaunch\":false,\"AmbientLaunchConfigured\":true,\"Restore\":false}"
            );
            Check(
                !s.AmbientOnLaunch && s.AmbientLaunchConfigured && !s.Restore,
                "Explicit opt-out remains off"
            );
            s = Read("{\"Presets\":[],\"AmbientOnLaunch\":true,\"AmbientLaunchConfigured\":true}");
            Check(s.AmbientOnLaunch, "Explicit opt-in remains on");
            using (var stream = new MemoryStream())
            {
                s.AmbientOnLaunch = false;
                new DataContractJsonSerializer(typeof(Settings)).WriteObject(stream, s);
                stream.Position = 0;
                s = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(stream);
                Check(
                    !s.AmbientOnLaunch && s.AmbientLaunchConfigured,
                    "User's later opt-out survives serialization/restart"
                );
            }
            s = Read("{\"Presets\":[]}");
            Check(
                s.ShowDashboardOnStartup && s.MonitorSeconds == 1 && s.WindowWidth == 1240,
                "Legacy settings get dashboard defaults"
            );
            s = Read(
                "{\"Presets\":[],\"ShowDashboardOnStartup\":false,\"MonitorSeconds\":5,\"WindowScreen\":\"display-test\",\"WindowLeft\":0.7}"
            );
            Check(
                !s.ShowDashboardOnStartup
                    && s.MonitorSeconds == 5
                    && s.WindowScreen == "display-test"
                    && s.WindowLeft == 0.7,
                "Explicit dashboard startup and placement choices survive loading"
            );
            Check(
                s.FirstMetric == null && s.SecondMetric == null,
                "Older profiles lost automatic metric defaults."
            );
            s.FirstMetric = new MetricSlotSetting { Id = "CpuFan" };
            s.SecondMetric = new MetricSlotSetting
            {
                Id = "Sensor:example",
                Label = "Inlet",
                Unit = "°C",
            };
            using (var stream = new MemoryStream())
            {
                var serializer = new DataContractJsonSerializer(typeof(Settings));
                serializer.WriteObject(stream, s);
                stream.Position = 0;
                s = (Settings)serializer.ReadObject(stream);
            }
            Check(
                s.FirstMetric.Id == "CpuFan"
                    && s.SecondMetric.Id == "Sensor:example"
                    && s.SecondMetric.Label == "Inlet"
                    && s.SecondMetric.Unit == "°C",
                "Independent dashboard metric settings lost in a round trip."
            );
            Console.WriteLine(
                "PASS: on-demand companion default, legacy migration and explicit startup opt-out persistence; user settings not accessed."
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
