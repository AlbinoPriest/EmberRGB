using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EmberRGB
{
    public sealed class MetricHistoryGraph : FrameworkElement
    {
        public MetricHistory History;
        public MetricHistory Comparison;
        public Brush LineBrush;
        public bool DrawHitArea = true;
        public bool FitRange, ShowArea, SmoothLine, ShowVerticalGrid;
        public bool ShowHoverTooltip = true;
        public double MinimumSpan;
        public double? InspectionFraction { get { return inspectionFraction; } }
        public int SampleLimit = MetricHistory.Capacity;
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
                InspectAtFraction(ActualWidth > 0 ? e.GetPosition(this).X / ActualWidth : 0, ShowHoverTooltip);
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
            if (Comparison != null)
            {
                var other = Comparison.SampleAtFraction(inspectionFraction.Value);
                text = "CPU  " + (inspection != null && inspection.Value.HasValue ? Format(inspection.Value.Value) : "—")
                    + "   GPU  " + (other != null && other.Value.HasValue ? Format(other.Value.Value) : "—")
                    + (inspection == null ? "" : "\n" + inspection.Time.ToLocalTime().ToString("HH:mm:ss"));
            }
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

        StreamGeometry HistoryPath(List<List<Point>> segments, double height, bool fill)
        {
            var geometry = new StreamGeometry();
            using (var draw = geometry.Open())
                foreach (var segment in segments)
                {
                    var first = segment[0];
                    draw.BeginFigure(fill ? new Point(first.X, height) : first, fill, fill);
                    if (fill)
                        draw.LineTo(first, false, false);
                    for (int i = 1; i < segment.Count; i++)
                    {
                        var before = segment[i - 1];
                        var after = segment[i];
                        if (!SmoothLine || after.X <= before.X)
                        {
                            draw.LineTo(after, !fill, true);
                            continue;
                        }
                        double dx = (after.X - before.X) / 3;
                        double min = Math.Min(before.Y, after.Y);
                        double max = Math.Max(before.Y, after.Y);
                        double outgoing = Tangent(segment, i - 1);
                        double incoming = Tangent(segment, i);
                        draw.BezierTo(new Point(before.X + dx, Math.Max(min, Math.Min(max, before.Y + dx * outgoing))),
                            new Point(after.X - dx, Math.Max(min, Math.Min(max, after.Y - dx * incoming))),
                            after, !fill, true);
                    }
                    if (fill)
                        draw.LineTo(new Point(segment[segment.Count - 1].X, height), false, false);
                }
            geometry.Freeze();
            return geometry;
        }

        static double Tangent(List<Point> points, int index)
        {
            if (index == 0 || index == points.Count - 1)
                return 0;
            var before = points[index] - points[index - 1];
            var after = points[index + 1] - points[index];
            if (before.X <= 0 || after.X <= 0 || before.Y * after.Y <= 0)
                return 0;
            double a = before.Y / before.X, b = after.Y / after.X;
            return 2 * a * b / (a + b);
        }

        DrawingGroup historyDrawing;
        MetricHistory drawnHistory;
        int drawnRevision, drawnLimit, drawnStyle;
        Size drawnSize;
        Color? drawnColor;
        Brush drawnAccent, drawnGrid;
        LinearGradientBrush historyWash;
        Color historyWashColor;
        double historyWashHeight;
        double? drawnCeiling;
        double drawnMinimumSpan, plotMin, plotMax, plotSeconds;
        DateTime plotStart;

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double width = ActualWidth, height = ActualHeight;
            if (width < 2 || height < 2)
                return;
            if (DrawHitArea)
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));

            var accent = LineBrush ?? AppearancePalette.DrawingBrush(this, "AccentBrush");
            var grid = ShowGrid || ShowVerticalGrid ? AppearancePalette.DrawingBrush(this, "GraphGridBrush") : null;
            var solid = accent as SolidColorBrush;
            Color? color = solid == null ? (Color?)null : solid.Color;
            int style = (ShowGrid ? 1 : 0) | (ShowVerticalGrid ? 2 : 0) | (FitRange ? 4 : 0)
                | (SmoothLine ? 8 : 0) | (ShowArea ? 16 : 0);
            int revision = History == null ? -1 : History.Revision;
            if (historyDrawing == null || !ReferenceEquals(drawnHistory, History) || drawnRevision != revision
                || drawnSize != RenderSize || drawnStyle != style || drawnCeiling != Ceiling || drawnLimit != SampleLimit
                || drawnMinimumSpan != MinimumSpan || !ReferenceEquals(drawnAccent, accent)
                || !ReferenceEquals(drawnGrid, grid) || drawnColor != color)
            {
                drawnHistory = History;
                drawnRevision = revision;
                drawnSize = RenderSize;
                drawnStyle = style;
                drawnCeiling = Ceiling;
                drawnLimit = SampleLimit;
                drawnMinimumSpan = MinimumSpan;
                drawnAccent = accent;
                drawnGrid = grid;
                drawnColor = color;
                if (historyDrawing == null)
                    historyDrawing = new DrawingGroup();
                plotSeconds = 0;
                using (var history = historyDrawing.Open())
                    DrawHistory(history, width, height, accent, grid);
            }
            dc.DrawDrawing(historyDrawing);
            if (inspection != null && plotSeconds > 0)
            {
                double x = Math.Max(0, Math.Min(width, (inspection.Time - plotStart).TotalSeconds / plotSeconds * (width - 2)));
                dc.DrawLine(new Pen(accent, 1), new Point(x, 0), new Point(x, height));
                if (inspection.Value.HasValue)
                    dc.DrawEllipse(accent, new Pen(AppearancePalette.DrawingBrush(this, "TextBrush"), 1),
                        new Point(x, PlotY(height, inspection.Value.Value)), 4, 4);
            }
        }

        double PlotY(double height, double value)
        {
            return (height - 1) * (1 - Math.Max(0, Math.Min(1, (value - plotMin) / (plotMax - plotMin))));
        }

        void DrawHistory(DrawingContext dc, double width, double height, Brush accent, Brush grid)
        {
            if (grid != null)
            {
                var pen = new Pen(grid, 1);
                if (ShowGrid)
                    for (int i = 0; i < 3; i++)
                    {
                        double y = i * (height - 1) / 2;
                        dc.DrawLine(pen, new Point(0, y), new Point(width, y));
                    }
                if (ShowVerticalGrid)
                {
                    dc.PushOpacity(.40);
                    for (int i = 1; i < 10; i++)
                        dc.DrawLine(pen, new Point(i * width / 10, 0), new Point(i * width / 10, height));
                    dc.Pop();
                }
            }
            if (History == null)
                return;
            var data = History.Points.Skip(Math.Max(0, History.Count - SampleLimit)).ToArray();
            if (data.Length == 0)
                return;
            double lowest = Double.PositiveInfinity, highest = Double.NegativeInfinity;
            foreach (var point in data)
                if (point.Value.HasValue)
                {
                    lowest = Math.Min(lowest, point.Value.Value);
                    highest = Math.Max(highest, point.Value.Value);
                }
            if (Double.IsPositiveInfinity(lowest))
                return;
            double min = FitRange ? lowest : 0;
            double max = Ceiling ?? Math.Max(min + 1, highest * (FitRange ? 1 : 1.12));
            if (FitRange)
            {
                double midpoint = (min + max) / 2;
                double span = Math.Max(MinimumSpan, (max - min) * 1.44);
                min = midpoint - span / 2;
                max = midpoint + span / 2;
            }
            plotMin = min;
            plotMax = max;
            plotStart = data[0].Time;
            plotSeconds = (data[data.Length - 1].Time - plotStart).TotalSeconds;
            if (plotSeconds <= 0)
                plotSeconds = 1;
            var segments = new List<List<Point>>();
            List<Point> current = null;
            DateTime previous = DateTime.MinValue;
            foreach (var point in data)
            {
                if (!point.Value.HasValue)
                {
                    current = null;
                    continue;
                }
                if (current == null || (point.Time - previous).TotalSeconds > 15)
                {
                    current = new List<Point>();
                    segments.Add(current);
                }
                double x = (point.Time - data[0].Time).TotalSeconds / plotSeconds * (width - 2);
                current.Add(new Point(x, PlotY(height, point.Value.Value)));
                previous = point.Time;
            }
            if (ShowArea && accent is SolidColorBrush)
            {
                var top = ((SolidColorBrush)accent).Color;
                if (historyWash == null || top != historyWashColor || height != historyWashHeight)
                {
                    historyWash = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0), EndPoint = new Point(0, height),
                        MappingMode = BrushMappingMode.Absolute,
                    };
                    historyWash.GradientStops.Add(new GradientStop(Color.FromArgb(91, top.R, top.G, top.B), 0));
                    historyWash.GradientStops.Add(new GradientStop(Color.FromArgb(58, top.R, top.G, top.B), .43));
                    historyWash.GradientStops.Add(new GradientStop(Color.FromArgb(0, top.R, top.G, top.B), 1));
                    historyWash.Freeze();
                    historyWashColor = top;
                    historyWashHeight = height;
                }
                dc.DrawGeometry(historyWash, null, HistoryPath(segments, height, true));
            }
            dc.DrawGeometry(null, new Pen(accent, ShowArea ? 1.25 : 1.5), HistoryPath(segments, height, false));
            if (ShowArea && data[data.Length - 1].Value.HasValue)
            {
                var latest = data[data.Length - 1];
                var position = new Point(Math.Max(2, width - 2), PlotY(height, latest.Value.Value));
                dc.DrawEllipse(accent, null, position, 1.7, 1.7);
            }
        }
    }
}
