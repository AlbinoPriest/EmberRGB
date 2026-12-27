using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AmbientLite.Control;

namespace EmberRGB
{
    public sealed partial class App
    {
        readonly DispatcherTimer capturePreviewTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(450),
        };
        Border capturePreviewCard;
        Button capturePreviewButton;
        CheckBox captureBlackBars,
            captureHdr;
        TextBlock capturePreviewStatus;
        AmbientFrameView captureFrameView;
        bool capturePreviewReading;
        int capturePreviewGeneration;

        void ConfigureCapturePreview(StackPanel body, Grid header, Button connect)
        {
            capturePreviewButton = new Button
            {
                Content = "Show preview",
                FontSize = 12,
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            header.ColumnDefinitions.Insert(1, new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(capturePreviewButton, 1);
            Grid.SetColumn(connect, 2);
            header.Children.Add(capturePreviewButton);
            var preview = new StackPanel();
            preview.Children.Add(AmbientText("Capture preview", 17));
            capturePreviewStatus = AmbientText(
                "Start Screen sync to see the sampled screen and strip output.",
                12
            );
            capturePreviewStatus.Foreground = ThemeBrush("MutedBrush");
            preview.Children.Add(capturePreviewStatus);
            captureFrameView = new AmbientFrameView { Height = 157, Margin = new Thickness(0, 4, 0, 8) };
            System.Windows.Automation.AutomationProperties.SetName(
                captureFrameView,
                "Captured screen with highlighted sample regions and LED output"
            );
            preview.Children.Add(captureFrameView);
            var controls = new WrapPanel();
            var regions = new CheckBox
            {
                Content = "Sampled edges",
                IsChecked = true,
                Margin = new Thickness(0, 0, 14, 0),
            };
            regions.Click += (s, e) =>
            {
                captureFrameView.ShowRegions = regions.IsChecked == true;
                captureFrameView.InvalidateVisual();
            };
            controls.Children.Add(regions);
            captureBlackBars = new CheckBox
            {
                Content = "Ignore black bars",
                Margin = new Thickness(0, 0, 14, 0),
            };
            captureHdr = new CheckBox
            {
                Content = "HDR tone mapping",
                ToolTip =
                    "Uses a high-precision capture surface when Windows supplies one. Changing this may briefly restart capture.",
            };
            foreach (var option in new[] { captureBlackBars, captureHdr })
            {
                option.Click += (s, e) => AmbientEdited();
                controls.Children.Add(option);
            }
            preview.Children.Add(controls);
            capturePreviewCard = AmbientCard(preview);
            capturePreviewCard.Visibility = Visibility.Collapsed;
            body.Children.Insert(1, capturePreviewCard);
            capturePreviewButton.Click += (s, e) =>
            {
                bool open = capturePreviewCard.Visibility != Visibility.Visible;
                capturePreviewCard.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                capturePreviewButton.Content = open ? "Hide preview" : "Show preview";
            };
            capturePreviewCard.IsVisibleChanged += (s, e) => UpdateCapturePreview();
            window.StateChanged += (s, e) => UpdateCapturePreview();
            capturePreviewTimer.Tick += async (s, e) => await ReadCapturePreview();
        }

        bool CapturePreviewActive
        {
            get
            {
                return capturePreviewCard != null
                    && capturePreviewCard.IsVisible
                    && window.WindowState != WindowState.Minimized
                    && ambient != null
                    && ambient.CaptureCalibration
                    && ambient.Running
                    && ambient.Settings.Mode == "screen"
                    && !quitting
                    && !exitDraining;
            }
        }

        void UpdateCapturePreview()
        {
            if (capturePreviewCard == null)
                return;
            bool supported = ambient != null && ambient.CaptureCalibration;
            bool screen = supported && ambient.Settings.Mode == "screen";
            captureBlackBars.IsEnabled = screen && !busy;
            captureHdr.IsEnabled = screen && !busy && !ambient.Settings.Compatibility;
            if (CapturePreviewActive)
            {
                if (!capturePreviewTimer.IsEnabled)
                {
                    capturePreviewStatus.Text = "Waiting for the first captured frame…";
                    capturePreviewTimer.Start();
                }
            }
            else
            {
                capturePreviewTimer.Stop();
                capturePreviewGeneration++;
                captureFrameView.SetFrame(null);
                capturePreviewStatus.Text = !supported
                    ? "Connect the bundled AmbientLite companion to use capture preview."
                    : "Start Screen sync to see the sampled screen and strip output.";
            }
        }

        async Task ReadCapturePreview()
        {
            if (!CapturePreviewActive)
            {
                UpdateCapturePreview();
                return;
            }
            if (capturePreviewReading || busy)
                return;
            capturePreviewReading = true;
            int generation = capturePreviewGeneration;
            try
            {
                var request = new Request { Command = "preview" };
                var reply =
                    ambientTransport == null
                        ? await Wire.Call(request, 500)
                        : await ambientTransport(request);
                if (!CapturePreviewActive || generation != capturePreviewGeneration)
                    return;
                var frame = reply.Ok ? reply.Preview : null;
                if (
                    frame != null
                    && !String.Equals(
                        frame.Monitor,
                        ambient.Settings.Monitor,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    frame = null;
                captureFrameView.SetFrame(frame);
                if (frame == null)
                {
                    capturePreviewStatus.Text = "Waiting for the selected screen…";
                    return;
                }
                string display = frame.Monitor;
                if (ambient.Displays != null)
                    foreach (var item in ambient.Displays)
                        if (item.Id == frame.Monitor)
                            display = item.Name;
                string mode =
                    frame.Hdr ? "HDR tone mapped"
                    : ambient.Settings.HdrToneMapping == true ? "SDR capture"
                    : "Screen sync";
                capturePreviewStatus.Text = display + " · " + mode + " · Strip output below";
            }
            catch (Exception)
            {
                if (generation == capturePreviewGeneration)
                {
                    captureFrameView.SetFrame(null);
                    capturePreviewStatus.Text = "Capture preview is temporarily unavailable.";
                }
            }
            finally
            {
                capturePreviewReading = false;
            }
        }
    }

    sealed class AmbientFrameView : FrameworkElement
    {
        CapturePreview frame;
        BitmapSource image;
        byte[] strip;
        public bool ShowRegions = true;

        public void SetFrame(CapturePreview value)
        {
            if (value == null && frame == null)
                return;
            frame = null;
            image = null;
            strip = null;
            if (value != null)
            {
                int length = value.SideLeds * 2 + value.TopLeds;
                if (
                    value.SideLeds < 1
                    || value.SideLeds > 126
                    || value.TopLeds < 1
                    || length > 254
                    || value.Left < 0
                    || value.Top < 0
                    || value.Right > CapturePreview.SourceWidth
                    || value.Bottom > CapturePreview.SourceHeight
                    || value.Left >= value.Right
                    || value.Top >= value.Bottom
                )
                    throw new FormatException("Invalid preview geometry.");
                var pixels = Convert.FromBase64String(value.Pixels);
                var colours = Convert.FromBase64String(value.Strip);
                if (
                    pixels.Length != CapturePreview.Width * CapturePreview.Height * 2
                    || colours.Length != length * 3
                )
                    throw new FormatException("Invalid preview image.");
                image = BitmapSource.Create(
                    CapturePreview.Width,
                    CapturePreview.Height,
                    96,
                    96,
                    PixelFormats.Bgr565,
                    null,
                    pixels,
                    CapturePreview.Width * 2
                );
                frame = value;
                strip = colours;
            }
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            if (frame == null)
                return;
            double width = Math.Min(ActualWidth - 2, 355),
                height = ActualHeight - 22;
            if (width < 12 || height < 12)
                return;
            double aspect =
                frame.DisplayWidth > 0 && frame.DisplayHeight > 0
                    ? Math.Max(.35, Math.Min(8.0, (double)frame.DisplayWidth / frame.DisplayHeight))
                    : 2.0;
            width = Math.Min(width, height * aspect);
            height = width / aspect;
            var area = new Rect((ActualWidth - width) / 2, 0, width, height);
            drawing.DrawImage(image, area);
            if (ShowRegions)
            {
                double x = width / CapturePreview.SourceWidth,
                    y = height / CapturePreview.SourceHeight;
                var pen = new Pen(AppearancePalette.DrawingBrush(this, "AccentBrush"), 1)
                {
                    DashStyle = DashStyles.Dash,
                };
                drawing.DrawRectangle(
                    null,
                    pen,
                    new Rect(area.X + frame.Left * x, frame.Top * y, 20 * x, (frame.Bottom - frame.Top) * y)
                );
                drawing.DrawRectangle(
                    null,
                    pen,
                    new Rect(
                        area.X + (frame.Right - 20) * x,
                        frame.Top * y,
                        20 * x,
                        (frame.Bottom - frame.Top) * y
                    )
                );
                drawing.DrawRectangle(
                    null,
                    pen,
                    new Rect(area.X + frame.Left * x, frame.Top * y, (frame.Right - frame.Left) * x, 12 * y)
                );
            }
            int count = strip.Length / 3;
            double step = width / count;
            for (int i = 0; i < count; i++)
            {
                int index = (frame.Reverse ? count - 1 - i : i) * 3;
                drawing.DrawRectangle(
                    new SolidColorBrush(Color.FromRgb(strip[index], strip[index + 1], strip[index + 2])),
                    null,
                    new Rect(area.X + i * step, height + 10, step, 6)
                );
            }
        }
    }
}
