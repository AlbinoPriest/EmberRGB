using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EmberRGB
{
    public sealed partial class App
    {
        Grid quickSceneArtwork, quickScenePickerRow, quickSceneButtons;
        Button quickSceneSetup;
        static readonly SceneProfile EmptyScenePreview = new SceneProfile();
        readonly System.Collections.Generic.List<Button> quickSceneTiles =
            new System.Collections.Generic.List<Button>();
        SceneProfile quickIllustratedScene;

        void RebuildQuickSceneArtwork()
        {
            if (quickSceneArtwork == null)
                return;
            quickSceneArtwork.Children.Clear();
            quickSceneArtwork.ColumnDefinitions.Clear();
            quickSceneTiles.Clear();
            quickIllustratedScene = null;
            quickSceneButtons.Children.Clear();
            quickSceneButtons.ColumnDefinitions.Clear();
            var items = quickScenes.Items.OfType<ComboBoxItem>().Where(item => item.Tag is SceneProfile).ToList();
            bool folio = QuickPanelDesign == FolioDesign;
            var sceneButtons = folio ? quickSceneArtwork : quickSceneButtons;
            quickSceneButtons.Visibility = !folio && items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            quickScenePickerRow.Visibility = items.Count > 3 ? Visibility.Visible : Visibility.Collapsed;
            var shortcuts = items.OrderByDescending(item => ((SceneProfile)item.Tag).Name == activeScene).Take(3).ToArray();
            for (int i = 0; i < shortcuts.Length; i++)
            {
                var item = shortcuts[i];
                var scene = (SceneProfile)item.Tag;
                var label = QuickText(scene.Name);
                label.TextWrapping = TextWrapping.NoWrap;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                label.TextAlignment = TextAlignment.Center;
                label.Margin = new Thickness(4, 6, 4, 6);
                var content = new StackPanel { ClipToBounds = true };
                if (folio)
                    content.Children.Add(SceneImage(scene, false, 55));
                content.Children.Add(label);
                var tile = new Button
                {
                    Content = content,
                    Tag = item,
                    ToolTip = "Run " + scene.Name,
                    Padding = new Thickness(folio ? 3 : 1),
                    Margin = new Thickness(0, 2, i < shortcuts.Length - 1 ? 8 : 0, 2),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    MinHeight = 28,
                };
                System.Windows.Automation.AutomationProperties.SetName(tile, "Run scene " + scene.Name);
                tile.Click += async (sender, args) =>
                {
                    quickScenes.SelectedItem = item;
                    if (folio)
                        PlayDesignEntrance((FrameworkElement)tile.Content, 0, 4, 195);
                    await RunQuickScene();
                };
                Grid.SetColumn(tile, i);
                quickSceneTiles.Add(tile);
                sceneButtons.ColumnDefinitions.Add(new ColumnDefinition());
                sceneButtons.Children.Add(tile);
            }
            if (QuickPanelDesign == FolioDesign && quickSceneTiles.Count == 0)
                quickSceneArtwork.Children.Add(SceneImage(EmptyScenePreview, false, 62));
            UpdateQuickSceneArtwork(false);
        }

        void UpdateQuickSceneArtwork(bool animate = true)
        {
            if (quickSceneArtwork == null)
                return;
            var selectedItem = quickScenes.SelectedItem as ComboBoxItem;
            var scene = selectedItem == null ? null : selectedItem.Tag as SceneProfile;
            foreach (var tile in quickSceneTiles)
            {
                var item = (ComboBoxItem)tile.Tag;
                var profile = (SceneProfile)item.Tag;
                bool current = profile.Name == activeScene;
                var content = (StackPanel)tile.Content;
                var label = (TextBlock)content.Children[content.Children.Count - 1];
                label.Text = current ? "✓ " + profile.Name : profile.Name;
                System.Windows.Automation.AutomationProperties.SetItemStatus(tile, current ? "Active scene" : "");
                tile.IsEnabled = quickScenes.IsEnabled;
                QuickChoice(tile, current);
            }
            if (QuickPanelDesign != FolioDesign)
            {
                scene = scene ?? quickScenes.Items.OfType<ComboBoxItem>().Select(item => item.Tag)
                    .OfType<SceneProfile>().FirstOrDefault() ?? EmptyScenePreview;
                if (!ReferenceEquals(scene, quickIllustratedScene))
                {
                    quickIllustratedScene = scene;
                    quickSceneArtwork.Children.Clear();
                    if (scene != null)
                    {
                        var image = SceneImage(scene, true, QuickPanelDesign == TraceDesign ? 163 : 128);
                        quickSceneArtwork.Children.Add(image);
                        if (animate && quickWindow.IsVisible && DesignMotionEnabled)
                        {
                            image.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(
                                .25, 1, TimeSpan.FromMilliseconds(220)) { FillBehavior = FillBehavior.Stop });
                            var slide = new TranslateTransform();
                            image.RenderTransform = slide;
                            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(
                                5, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase() });
                        }
                    }
                }
            }
            quickSceneArtwork.Visibility = quickSceneArtwork.Children.Count == 0
                ? Visibility.Collapsed : Visibility.Visible;
        }

        static Image SceneImage(SceneProfile scene, bool desk, double height)
        {
            string name = scene.Name ?? "";
            bool night = name.IndexOf("gam", StringComparison.OrdinalIgnoreCase) >= 0
                || !String.IsNullOrEmpty(scene.Executable) || scene.AnySteamGame;
            bool evening = name.IndexOf("even", StringComparison.OrdinalIgnoreCase) >= 0;
            var light = night ? Color.FromRgb(132, 220, 226)
                : evening ? Color.FromRgb(255, 196, 124) : Color.FromRgb(244, 154, 132);
            string hex = scene.AmbientColour ?? (scene.Lighting == null ? null
                : scene.Lighting.Select(p => p.Colour).FirstOrDefault(value => !String.IsNullOrEmpty(value)));
            uint rgb;
            if (hex != null && hex.Length == 7 && hex[0] == '#'
                && UInt32.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                light = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open())
            {
                var accent = new SolidColorBrush(light);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18, 19, 23)), null, new Rect(0, 0, 310, 142));
                if (desk)
                {
                    var glow = new RadialGradientBrush(Color.FromArgb(115, light.R, light.G, light.B), Colors.Transparent);
                    dc.DrawEllipse(glow, null, new Point(151, 66), 157, 71);
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(31, 31, 37)), null, new Rect(0, 112, 310, 30));
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(17, 18, 22)),
                        new Pen(new SolidColorBrush(Color.FromRgb(94, 89, 92)), 1.5),
                        new Rect(39, 19, 177, 82), 5, 5);
                    dc.DrawRectangle(Brushes.DimGray, null, new Rect(123, 101, 9, 12));
                    dc.DrawRoundedRectangle(Brushes.DimGray, null, new Rect(105, 112, 45, 3), 1, 1);
                    dc.DrawRoundedRectangle(Brushes.Black, null, new Rect(77, 120, 97, 15), 3, 3);
                    for (int i = 0; i < 13; i++)
                        for (int row = 0; row < 3; row++)
                            dc.DrawRectangle(accent, null, new Rect(81 + i * 7, 123 + row * 3, 5, 1.5));
                    dc.DrawEllipse(Brushes.Black, new Pen(Brushes.DimGray, 1), new Point(194, 128), 6, 8);
                    dc.DrawRoundedRectangle(Brushes.Black, new Pen(Brushes.DimGray, 1),
                        new Rect(228, 29, 42, 84), 4, 4);
                    for (int i = 0; i < 3; i++)
                    {
                        var center = new Point(249, 45 + i * 24);
                        dc.DrawEllipse(null, new Pen(accent, 1.3), center, 8.5, 8.5);
                        dc.DrawEllipse(Brushes.DimGray, null, center, 2.5, 2.5);
                    }
                    dc.PushTransform(new MatrixTransform(169.0 / 310, 0, 0, 74.0 / 142, 43, 23));
                }
                var sky = new LinearGradientBrush(night ? Color.FromRgb(25, 37, 74) : Color.FromRgb(70, 53, 78), light, 65);
                dc.DrawRectangle(sky, null, new Rect(0, 0, 310, 142));
                dc.DrawEllipse(night ? Brushes.LightCyan : Brushes.PeachPuff, null,
                    new Point(night ? 85 : 227, evening ? 73 : 49), night ? 15 : 23, night ? 15 : 23);
                if (night)
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(125, 139, 247, 237)), null,
                        Geometry.Parse("M0 39 Q75 2 157 39 T310 29 L310 40 Q230 73 153 48 T0 47 Z"));
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(170, 72, 59, 81)), null,
                    Geometry.Parse("M0 111 L46 79 82 96 128 67 178 102 221 74 266 91 310 66 V142 H0 Z"));
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(40, 42, 56)), null,
                    Geometry.Parse("M0 112 L54 101 98 110 147 91 213 114 275 93 310 102 V142 H0 Z"));
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(25, 27, 35)), null,
                    Geometry.Parse("M0 122 Q74 138 139 126 T310 116 V142 H0 Z"));
                if (desk)
                    dc.Pop();
            }
            drawing.Freeze();
            var source = new DrawingImage(drawing);
            source.Freeze();
            return new Image { Source = source, Height = height, Stretch = desk ? Stretch.Fill : Stretch.UniformToFill,
                ClipToBounds = true, IsHitTestVisible = false };
        }
    }
}
