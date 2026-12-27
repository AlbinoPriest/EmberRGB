using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed class MetricHistoryGraph : FrameworkElement
    {
        public MetricHistory History;
        public double? Ceiling;
        public Func<double, string> Format = v => v.ToString("0.0");
        public bool ShowGrid = true;
        public string InspectionText { get; private set; }
        double? inspectionFraction;
        MetricHistory.Point inspection;
        bool showInspection;
        ToolTip inspectionTip;

        public MetricHistoryGraph()
        {
            MouseMove += (s, e) =>
                InspectAtFraction(ActualWidth > 0 ? e.GetPosition(this).X / ActualWidth : 0, true);
            MouseLeave += (s, e) => ClearInspection();
            Unloaded += (s, e) => ClearInspection();
        }

        public void InspectAtFraction(double fraction, bool showTooltip)
        {
            inspectionFraction = Math.Max(
                0,
                Math.Min(1, Double.IsNaN(fraction) || Double.IsInfinity(fraction) ? 0 : fraction)
            );
            showInspection = showTooltip;
            inspection = History == null ? null : History.SampleAtFraction(inspectionFraction.Value);
            string text =
                inspection == null
                    ? "No recorded samples"
                    : (inspection.Value.HasValue ? Format(inspection.Value.Value) : "Not sampled")
                        + "\n"
                        + inspection.Time.ToLocalTime().ToString("HH:mm:ss");
            if (InspectionText != text)
            {
                InspectionText = text;
                if (inspectionTip != null)
                    inspectionTip.Content = text;
            }
            if (showTooltip)
            {
                if (inspectionTip == null)
                    inspectionTip = new ToolTip
                    {
                        Content = text,
                        PlacementTarget = this,
                        Placement = PlacementMode.MousePoint,
                        HorizontalOffset = 14,
                        VerticalOffset = 16,
                        IsHitTestVisible = false,
                        StaysOpen = true,
                        Style = TryFindResource(typeof(ToolTip)) as Style,
                        Background = AppearancePalette.DrawingBrush(this, "RaisedBrush"),
                        Foreground = AppearancePalette.DrawingBrush(this, "TextBrush"),
                    };
                inspectionTip.IsOpen = true;
            }
            InvalidateVisual();
        }

        public void ClearInspection()
        {
            inspectionFraction = null;
            inspection = null;
            showInspection = false;
            if (inspectionTip != null)
                inspectionTip.IsOpen = false;
            InvalidateVisual();
        }

        public void Refresh()
        {
            if (inspectionFraction.HasValue)
                InspectAtFraction(inspectionFraction.Value, showInspection);
            else
                InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double width = ActualWidth,
                height = ActualHeight;
            if (width < 2 || height < 2)
                return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
            var accent = AppearancePalette.DrawingBrush(this, "AccentBrush");
            var gridPen = new Pen(AppearancePalette.DrawingBrush(this, "GraphGridBrush"), 1);
            if (ShowGrid)
                for (int i = 0; i < 3; i++)
                    dc.DrawLine(
                        gridPen,
                        new Point(0, i * (height - 1) / 2),
                        new Point(width, i * (height - 1) / 2)
                    );
            if (History == null)
                return;
            var data = History.Points.ToArray();
            if (data.Length < 2)
                return;
            var valid = data.Where(p => p.Value.HasValue).Select(p => p.Value.Value).ToArray();
            if (valid.Length == 0)
                return;
            double max = Ceiling ?? Math.Max(1, valid.Max() * 1.12);
            double seconds = Math.Max(1, (data[data.Length - 1].Time - data[0].Time).TotalSeconds);
            var geometry = new StreamGeometry();
            using (var draw = geometry.Open())
            {
                bool drawing = false;
                DateTime previous = DateTime.MinValue;
                foreach (var point in data)
                {
                    if (!point.Value.HasValue)
                    {
                        drawing = false;
                        continue;
                    }
                    double x = (point.Time - data[0].Time).TotalSeconds / seconds * width,
                        y = (height - 1) * (1 - Math.Max(0, Math.Min(1, point.Value.Value / max)));
                    var position = new Point(x, y);
                    if (!drawing || (point.Time - previous).TotalSeconds > 15)
                    {
                        draw.BeginFigure(position, false, false);
                        drawing = true;
                    }
                    else
                        draw.LineTo(position, true, false);
                    previous = point.Time;
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, new Pen(accent, 1.5), geometry);
            if (inspection != null)
            {
                double x = Math.Max(
                    0,
                    Math.Min(width, (inspection.Time - data[0].Time).TotalSeconds / seconds * width)
                );
                dc.DrawLine(new Pen(accent, 1), new Point(x, 0), new Point(x, height));
                if (inspection.Value.HasValue)
                {
                    double y = (height - 1) * (1 - Math.Max(0, Math.Min(1, inspection.Value.Value / max)));
                    dc.DrawEllipse(
                        accent,
                        new Pen(AppearancePalette.DrawingBrush(this, "TextBrush"), 1),
                        new Point(x, y),
                        4,
                        4
                    );
                }
            }
        }
    }
}
