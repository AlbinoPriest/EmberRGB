using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace EmberRGB
{
    public sealed partial class App
    {
        LightingPreset trayLightingDraft;
        LightingPreset TrayLightingDraft
        {
            get
            {
                if (trayLightingDraft == null)
                    trayLightingDraft = settings.Last == null
                        ? new LightingPreset { Colour = "#F39485", Brightness = 50, Mode = 1 }
                        : LightingStateMemory.Copy(settings.Last, settings.Last.Zones);
                return trayLightingDraft;
            }
        }

        double QuickLightingLevel
        {
            get { return window == null ? TrayLightingDraft.Brightness : Find<Slider>("Brightness").Value; }
        }

        string QuickLightingColour
        {
            get { return window == null ? TrayLightingDraft.Colour : Find<TextBox>("Hex").Text; }
        }

        IEnumerable<AuraZone> SelectedLightingZones()
        {
            if (window != null)
                return zones.Where(z => z.Value.IsChecked == true).Select(z => z.Key);
            if (aura == null)
                return Enumerable.Empty<AuraZone>();
            var selected = lightingSelection ?? (settings.Last == null ? null : settings.Last.Zones);
            return aura.Zones.Where(z => selected == null ? !z.SelectExplicitly : selected.Contains(z.Key));
        }

        string TrayLightingTargets()
        {
            var names = SelectedLightingZones().Select(z => z.DeviceName).Distinct().ToArray();
            return names.Length == 0 ? "Choose a device to get started"
                : names.Length == 1 ? FriendlyName(names[0]) : names.Length + " devices selected";
        }
    }
}
