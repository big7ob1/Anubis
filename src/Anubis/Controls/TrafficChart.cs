using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Anubis.Core.Models;

namespace Anubis.Controls;

/// <summary>Live dual-series area chart for download / upload throughput.</summary>
public sealed class TrafficChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<TrafficSample>?> SamplesProperty =
        AvaloniaProperty.Register<TrafficChart, IReadOnlyList<TrafficSample>?>(nameof(Samples));

    static TrafficChart()
    {
        AffectsRender<TrafficChart>(SamplesProperty);
    }

    public IReadOnlyList<TrafficSample>? Samples
    {
        get => GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 60 || h < 60) return;

        const double left = 44, right = 10, top = 12, bottom = 8;
        var plot = new Rect(left, top, w - left - right, h - top - bottom);

        // Grid + y labels
        var gridPen = new Pen(new SolidColorBrush(Color.Parse("#8FA0B8"), 0.14), 1);
        var labelBrush = new SolidColorBrush(Color.Parse("#7E92AE"));
        var typeface = new Typeface(new FontFamily("avares://Anubis/Assets/Fonts#Noto Sans Arabic"));

        var samples = Samples;
        double maxBps = 16 * 1024;
        if (samples is { Count: > 1 })
        {
            double m = 0;
            foreach (var s in samples) m = Math.Max(m, Math.Max(s.DownBytesPerSec, s.UpBytesPerSec));
            maxBps = Math.Max(m * 1.18, 20 * 1024);
        }

        for (int i = 0; i <= 4; i++)
        {
            double y = plot.Y + plot.Height * i / 4.0;
            if (i > 0)
                ctx.DrawLine(gridPen, new Point(plot.X, y), new Point(plot.X + plot.Width, y));
            var val = maxBps * (1 - i / 4.0);
            string label = val >= 1024 * 1024 ? $"{val / (1024 * 1024):0.0}M" : $"{val / 1024:0}K";
            var ft = new FormattedText("\u202D" + label + "\u202C", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10, labelBrush);
            ctx.DrawText(ft, new Point(plot.X - ft.Width - 8, y - ft.Height / 2));
        }
        // baseline
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#8FA0B8"), 0.25), 1), new Point(plot.X, plot.Bottom), new Point(plot.Right, plot.Bottom));

        if (samples is not { Count: > 1 }) return;

        var down = new List<Point>(samples.Count);
        var up = new List<Point>(samples.Count);
        int n = samples.Count;
        int peakIndex = 0;
        double peakVal = -1;
        for (int i = 0; i < n; i++)
        {
            double x = plot.X + plot.Width * i / (n - 1.0);
            double yd = plot.Bottom - (samples[i].DownBytesPerSec / maxBps) * plot.Height;
            double yu = plot.Bottom - (samples[i].UpBytesPerSec / maxBps) * plot.Height;
            down.Add(new Point(x, yd));
            up.Add(new Point(x, yu));
            if (samples[i].DownBytesPerSec > peakVal) { peakVal = samples[i].DownBytesPerSec; peakIndex = i; }
        }

        // Areas
        var downArea = BuildArea(down, plot);
        var downFill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.Parse("#38BDF8"), 0.30),
                new GradientStop(Color.Parse("#38BDF8"), 0.0)
            }
        };
        ctx.DrawGeometry(downFill, null, downArea);

        var upArea = BuildArea(up, plot);
        var upFill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.Parse("#D9A441"), 0.22),
                new GradientStop(Color.Parse("#D9A441"), 0.0)
            }
        };
        ctx.DrawGeometry(upFill, null, upArea);

        // Lines
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Color.Parse("#38BDF8")), 2.6, null, PenLineCap.Round, PenLineJoin.Round), BuildLine(down));
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Color.Parse("#F4D28C")), 2.4, null, PenLineCap.Round, PenLineJoin.Round), BuildLine(up));

        // Peak marker (down series)
        if (peakVal > 0)
        {
            var peak = down[peakIndex];
            var dashPen = new Pen(new SolidColorBrush(Color.Parse("#7DD3FC"), 0.35), 1, new DashStyle(new double[] { 3, 4 }, 0));
            ctx.DrawLine(dashPen, new Point(peak.X, peak.Y), new Point(peak.X, plot.Bottom));
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#7DD3FC")), new Pen(new SolidColorBrush(Color.Parse("#0B1526")), 2), peak, 4.6, 4.6);
        }
    }

    private static StreamGeometry BuildLine(IReadOnlyList<Point> pts)
    {
        var geo = new StreamGeometry();
        using var g = geo.Open();
        AddSmoothPath(g, pts);
        return geo;
    }

    private static StreamGeometry BuildArea(IReadOnlyList<Point> pts, Rect plot)
    {
        var geo = new StreamGeometry();
        using var g = geo.Open();
        AddSmoothPath(g, pts);
        g.LineTo(new Point(pts[^1].X, plot.Bottom));
        g.LineTo(new Point(pts[0].X, plot.Bottom));
        g.EndFigure(true);
        return geo;
    }

    private static void AddSmoothPath(StreamGeometryContext g, IReadOnlyList<Point> pts)
    {
        int n = pts.Count;
        g.BeginFigure(pts[0], false);
        if (n == 2)
        {
            g.LineTo(pts[1]);
            g.EndFigure(false);
            return;
        }
        for (int i = 0; i < n - 1; i++)
        {
            var p0 = pts[Math.Max(i - 1, 0)];
            var p1 = pts[i];
            var p2 = pts[i + 1];
            var p3 = pts[Math.Min(i + 2, n - 1)];
            var c1 = new Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0);
            var c2 = new Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0);
            g.CubicBezierTo(c1, c2, p2);
        }
        g.EndFigure(false);
    }
}
