using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Anubis.Controls;

/// <summary>The large central status ring. Reacts to a "Variant" string:
/// idle | waiting | busy | connected | error.</summary>
public sealed class StatusRing : Control
{
    public static readonly StyledProperty<string> VariantProperty =
        AvaloniaProperty.Register<StatusRing, string>(nameof(Variant), "idle");

    static StatusRing()
    {
        AffectsRender<StatusRing>(VariantProperty);
    }

    public string Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    private static (Color Color, Color Light, Color Dark, Color Icon, string Geometry, double[] Stops) Theme(string variant) => variant switch
    {
        "connected" => (Color.Parse("#34D399"), Color.Parse("#3BE3AE"), Color.Parse("#128C68"), Color.Parse("#052018"),
            "M5 12.5l4.6 4.6L19 7.5", new double[] { 0xFFF4D28C, 0xFFD9A441, 0xFF34D399, 0xFF38BDF8, 0xFFD9A441, 0xFFF4D28C }),
        "waiting" => (Color.Parse("#F4B740"), Color.Parse("#FFD98A"), Color.Parse("#B7791F"), Color.Parse("#241704"),
            "M8 3h8a3 3 0 0 1 3 3v12a3 3 0 0 1-3 3H8a3 3 0 0 1-3-3V6a3 3 0 0 1 3-3z M12 7.2v7 M9.2 11.4L12 14.2l2.8-2.8", new double[] { 0xFFF4D28C, 0xFFD9A441, 0xFFF59E0B, 0xFF8A6A2C, 0xFFD9A441, 0xFFF4D28C }),
        "busy" => (Color.Parse("#38BDF8"), Color.Parse("#8FE3FF"), Color.Parse("#1E8FBF"), Color.Parse("#04202E"),
            "M7 4v5M17 4v5M6 9h12v3a6 6 0 0 1-12 0V9zM12 18v3", new double[] { 0xFFF4D28C, 0xFF38BDF8, 0xFFD9A441, 0xFF34D399, 0xFF38BDF8, 0xFFF4D28C }),
        "error" => (Color.Parse("#F87171"), Color.Parse("#FCA5A5"), Color.Parse("#B91C1C"), Color.Parse("#2B0B0B"),
            "M12 3l9.5 16.5h-19L12 3z M12 9.5v4.5M12 17v.3", new double[] { 0xFFFCA5A5, 0xFFF87171, 0xFFB91C1C, 0xFFF87171, 0xFFFCA5A5 }),
        _ => (Color.Parse("#D9A441"), Color.Parse("#D9A441"), Color.Parse("#7A5A1E"), Color.Parse("#1B1305"),
            "M7 4v5M17 4v5M6 9h12v3a6 6 0 0 1-12 0V9zM12 18v3", new double[] { 0xFFE8C27A, 0xFFA8823A, 0xFF6E5524, 0xFFA8823A, 0xFFE8C27A })
    };

    private static Color ColorAt(double[] argb, double t)
    {
        t = Math.Clamp(t, 0, 1);
        double pos = t * (argb.Length - 1);
        int i = (int)Math.Floor(pos);
        if (i >= argb.Length - 1) return FromArgb(argb[^1]);
        double f = pos - i;
        var a = FromArgb(argb[i]);
        var b = FromArgb(argb[i + 1]);
        return Color.FromArgb(
            (byte)(a.A + (b.A - a.A) * f),
            (byte)(a.R + (b.R - a.R) * f),
            (byte)(a.G + (b.G - a.G) * f),
            (byte)(a.B + (b.B - a.B) * f));
    }

    private static Color FromArgb(double v)
    {
        uint u = (uint)v;
        return Color.FromArgb((byte)(u >> 24), (byte)(u >> 16), (byte)(u >> 8), (byte)u);
    }

    public override void Render(DrawingContext ctx)
    {
        double size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 10) return;
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var (accent, light, dark, iconColor, iconGeometry, stops) = Theme(Variant);
        bool dim = Variant == "idle";

        // Aura
        for (int i = 0; i < 6; i++)
        {
            double f = 1.16 - i * 0.06;
            ctx.DrawEllipse(new SolidColorBrush(accent, dim ? 0.018 : 0.035), null, c, size * 0.52 * f, size * 0.52 * f);
        }

        // Dashed tick ring + thin inner ring + cardinal dots
        double tickR = size * 0.505;
        var tickPen = new Pen(new SolidColorBrush(Color.Parse("#F4D28C"), 0.42), 1.4, new DashStyle(new double[] { 2, 9 }, 0), PenLineCap.Round);
        ctx.DrawEllipse(null, tickPen, c, tickR, tickR);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(accent, 0.22), 1), c, tickR - size * 0.028, tickR - size * 0.028);
        for (int k = 0; k < 4; k++)
        {
            double ang = k * Math.PI / 2 - Math.PI / 2;
            var p = new Point(c.X + Math.Cos(ang) * tickR, c.Y + Math.Sin(ang) * tickR);
            var dotColor = k switch { 0 => Color.Parse("#F4D28C"), 1 => accent, 2 => Color.Parse("#34D399"), _ => Color.Parse("#D9A441") };
            ctx.DrawEllipse(new SolidColorBrush(dotColor), null, p, 3.2, 3.2);
        }

        // Gradient ring drawn as many short arcs
        double ringR = size * 0.415;
        double thickness = size * 0.028;
        const int segs = 96;
        double startAngle = -Math.PI * 0.72; // decorative start
        for (int i = 0; i < segs; i++)
        {
            double t = i / (double)segs;
            double a0 = startAngle + t * Math.PI * 2;
            double a1 = startAngle + (t + 1.0 / segs) * Math.PI * 2 + 0.004;
            var p0 = new Point(c.X + Math.Cos(a0) * ringR, c.Y + Math.Sin(a0) * ringR);
            var p1 = new Point(c.X + Math.Cos(a1) * ringR, c.Y + Math.Sin(a1) * ringR);
            var col = ColorAt(stops, t);
            if (dim) col = Color.FromArgb(200, (byte)(col.R * 0.8), (byte)(col.G * 0.8), (byte)(col.B * 0.8));
            var pen = new Pen(new SolidColorBrush(col), thickness, null, PenLineCap.Round);
            ctx.DrawLine(pen, p0, p1);
        }

        // Inner disc
        double innerR = ringR - thickness / 2 - size * 0.018;
        var disc = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Variant switch { "waiting" => Color.Parse("#1D2438"), "error" => Color.Parse("#2A1720"), "connected" => Color.Parse("#13283E"), _ => Color.Parse("#13213A") }, 0),
                new GradientStop(Variant == "error" ? Color.Parse("#140C12") : Color.Parse("#070E1A"), 1)
            }
        };
        ctx.DrawEllipse(disc, new Pen(new SolidColorBrush(Color.Parse("#F4D28C"), 0.30), 1), c, innerR, innerR);

        // Icon badge
        var badgeCenter = new Point(c.X, c.Y - size * 0.135);
        double badgeR = size * 0.082;
        for (int i = 0; i < 4; i++)
            ctx.DrawEllipse(new SolidColorBrush(accent, 0.07), null, badgeCenter, badgeR * (1.25 + i * 0.16), badgeR * (1.25 + i * 0.16));

        var badgeBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops { new GradientStop(light, 0), new GradientStop(dark, 1) }
        };
        ctx.DrawEllipse(badgeBrush, null, badgeCenter, badgeR, badgeR);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Colors.White, 0.25), 1.2), badgeCenter, badgeR - 1, badgeR - 1);

        // Icon geometry
        var geo = Geometry.Parse(iconGeometry);
        double scale = (badgeR * 1.25) / 24.0;
        using (ctx.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(badgeCenter.X - 12 * scale, badgeCenter.Y - 12 * scale)))
        {
            var iconPen = new Pen(new SolidColorBrush(iconColor), 2.4, null, PenLineCap.Round, PenLineJoin.Round);
            ctx.DrawGeometry(null, iconPen, geo);
        }
    }
}
