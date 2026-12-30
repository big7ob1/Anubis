using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Anubis.Controls;

public sealed class Sparkline : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty =
        AvaloniaProperty.Register<Sparkline, IReadOnlyList<double>?>(nameof(Values));

    public static readonly StyledProperty<Color> LineColorProperty =
        AvaloniaProperty.Register<Sparkline, Color>(nameof(LineColor), Color.Parse("#38BDF8"));

    static Sparkline()
    {
        AffectsRender<Sparkline>(ValuesProperty, LineColorProperty);
    }

    public IReadOnlyList<double>? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Color LineColor
    {
        get => GetValue(LineColorProperty);
        set => SetValue(LineColorProperty, value);
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 20 || h < 10) return;

        var values = Values;
        var color = LineColor;

        if (values is not { Count: > 1 })
        {
            var dash = new Pen(new SolidColorBrush(color, 0.32), 2, new DashStyle(new double[] { 3, 6 }, 0), PenLineCap.Round);
            ctx.DrawLine(dash, new Point(4, h * 0.68), new Point(w - 4, h * 0.68));
            return;
        }

        double max = 1;
        foreach (var v in values) max = Math.Max(max, v);
        double pad = 5;
        var pts = new List<Point>(values.Count);
        for (int i = 0; i < values.Count; i++)
        {
            double x = pad + (w - pad * 2) * i / (values.Count - 1.0);
            double y = (h - 4) - (values[i] / max) * (h - 10);
            pts.Add(new Point(x, y));
        }

        // area
        var area = new StreamGeometry();
        using (var g = area.Open())
        {
            g.BeginFigure(pts[0], true);
            for (int i = 1; i < pts.Count; i++) g.LineTo(pts[i]);
            g.LineTo(new Point(pts[^1].X, h));
            g.LineTo(new Point(pts[0].X, h));
            g.EndFigure(true);
        }
        var fill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops { new GradientStop(color, 0.42), new GradientStop(color, 0.0) }
        };
        ctx.DrawGeometry(fill, null, area);

        // line
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(pts[0], false);
            for (int i = 1; i < pts.Count; i++) g.LineTo(pts[i]);
            g.EndFigure(false);
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color), 2.2, null, PenLineCap.Round, PenLineJoin.Round), line);

        // end dot
        var last = pts[^1];
        ctx.DrawEllipse(new SolidColorBrush(color), new Pen(new SolidColorBrush(Color.Parse("#0A1424")), 2), last, 3.4, 3.4);
    }
}
