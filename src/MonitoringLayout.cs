using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace EmberRGB {
 public sealed partial class App {
  const string EditorialMonitoring = "Editorial";
  static readonly FontFamily monitoringSerif = new FontFamily("Georgia");
  TextBlock editorialMonitoringHeading;
  readonly Dictionary<string, MetricHistoryGraph> editorialLoadGraphs = new Dictionary<string, MetricHistoryGraph>();

  void AddMonitoringLayoutSetting(Panel parent) {
   var section = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
   section.Children.Add(new TextBlock { Text = "Monitoring layout", FontWeight = FontWeights.Medium });
   var options = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
   foreach (string name in new[] { "Classic", EditorialMonitoring }) {
    var option = new RadioButton {
     Content = name,
     GroupName = "MonitoringLayout",
     IsChecked = (settings.MonitoringLayout == EditorialMonitoring) == (name == EditorialMonitoring)
    };
    AutomationProperties.SetName(option, name + " monitoring layout");
    option.Checked += (sender, args) => {
     settings.MonitoringLayout = name;
     shellLayout = -1;
     UpdateShellLayout(window.ActualWidth > 0 ? window.ActualWidth : window.Width,
      window.ActualHeight > 0 ? window.ActualHeight : window.Height);
     SaveSettings();
    };
    options.Children.Add(option);
   }
   section.Children.Add(options);
   parent.Children.Add(section);
  }

  void AddEditorialMonitoringHeading(Panel parent) {
   editorialMonitoringHeading = MonitorLabel("Monitoring", 30);
   editorialMonitoringHeading.FontFamily = monitoringSerif;
   editorialMonitoringHeading.Margin = new Thickness(0, 0, 0, 8);
   editorialMonitoringHeading.Visibility = Visibility.Collapsed;
   parent.Children.Add(editorialMonitoringHeading);
  }

  void StyleMonitoringCards(bool editorial) {
   editorialMonitoringHeading.Visibility = editorial ? Visibility.Visible : Visibility.Collapsed;
   foreach (var card in monitorCards) {
    if (card == monitorSensorSettingsCard) continue;
    card.CornerRadius = new CornerRadius(editorial ? 9 : 14);
   }
   foreach (var title in monitorSectionTitles) {
    title.FontFamily = editorial ? monitoringSerif : window.FontFamily;
    title.FontSize = editorial ? 19 : 15;
   }
   monitorTopAppsHeading.FontFamily = editorial ? monitoringSerif : window.FontFamily;
   monitorTopAppsHeading.FontSize = editorial ? 19 : 16;
   foreach (var key in new[] { "Cpu", "Gpu", "Memory" })
    monitorText[key].FontFamily = editorial ? monitoringSerif : window.FontFamily;
   foreach (var pair in editorialLoadGraphs)
    pair.Value.Visibility = editorial ? Visibility.Visible : Visibility.Collapsed;
   foreach (var key in new[] { "Cpu", "Gpu", "Memory" })
    monitorMeters[key].Visibility = editorial ? Visibility.Collapsed : Visibility.Visible;
  }

  void UpdateMonitorFanVisibility() {
   bool assigned = !string.IsNullOrEmpty(settings.GpuFanSensor);
   monitorOptionalRows["GpuFanLine"].Visibility = assigned ? Visibility.Visible : Visibility.Collapsed;
   monitorOptionalRows["GpuFanBar"].Visibility = assigned && settings.MonitoringLayout != EditorialMonitoring ? Visibility.Visible : Visibility.Collapsed;
  }

  void ApplyEditorialDensity() {
   foreach (var card in monitorCards)
    if (card != monitorSensorSettingsCard)
     card.Padding = new Thickness(13, 9, 13, 9);

   foreach (string key in new[] { "Cpu", "Gpu", "Memory" }) {
    bool memory = key == "Memory";
    var gauge = monitorGaugeHosts[key];
    gauge.Height = memory ? 36 : 66;
    monitorGaugeLabels[key].Width = gauge.Width;
    monitorGaugeLabels[key].Height = 37;
    monitorGaugeLabels[key].VerticalAlignment = VerticalAlignment.Top;
    monitorText[key].FontSize = 28;
   }

   // The numerical readings share two aligned columns. Load history replaces
   // the gauge arcs and small per-sensor bars in this layout.
   foreach (var row in monitorProcessorRows.Values) {
    row.ColumnDefinitions[0].Width = new GridLength(116);
    var readings = (StackPanel)row.Children[1];
    readings.Margin = new Thickness(8, 0, 0, 0);
    foreach (FrameworkElement item in readings.Children) {
     if (item is MonitorMeter) continue;
     item.Margin = new Thickness(0, 2, 0, 2);
    }
   }
   monitorMiddleGrid.Margin = new Thickness(0, 7, 0, 7);
   monitorText["Download"].FontSize = monitorText["Upload"].FontSize = 14;
   foreach (var leader in monitorLeaderRows.Values)
    leader.Margin = new Thickness(0, 6, 0, 0);
  }

  void AddEditorialLoadGraph(string key, Grid gauge) {
   var graph = new MetricHistoryGraph {
    Height = 20, Margin = new Thickness(9, 0, 9, 1),
    VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
    Visibility = Visibility.Collapsed, ShowGrid = false
   };
   AutomationProperties.SetName(graph, key == "Cpu" ? "Recent CPU load" : "Recent GPU load");
   editorialLoadGraphs.Add(key, graph);
   gauge.Children.Add(graph);
  }

  void RefreshEditorialLoadGraphs() {
   if (settings.MonitoringLayout != EditorialMonitoring) return;
   foreach (var pair in editorialLoadGraphs) {
    MetricHistory history;
    if (detailHistories.TryGetValue(pair.Key, out history)) {
     pair.Value.History = history;
     pair.Value.Refresh();
    }
   }
  }
 }
}
