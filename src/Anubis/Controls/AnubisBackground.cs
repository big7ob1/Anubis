using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Anubis.Controls;

/// <summary>Decorative Egyptian-night backdrop: gradient sky, moon, stars and pyramids.</summary>
public sealed class AnubisBackground : Control
{
    private static readonly (double X, double Y, double R, double A)[] Stars =
    {
        (0.075, 0.09, 1.2, .55), (0.16, 0.15, 1.0, .45), (0.26, 0.07, 1.4, .55), (0.35, 0.12, 0.9, .4),
        (0.44, 0.06, 1.1, .5), (0.61, 0.088, 1.0, .45), (0.70, 0.14, 1.3, .55), (0.81, 0.07, 0.9, .4),
        (0.905, 0.12, 1.2, .5), (0.956, 0.22, 1.0, .45), (0.04, 0.30, 1.0, .4), (0.21, 0.25, 0.8, .35),
        (0.775, 0.25, 1.0, .45), (0.962, 0.06, 0.9, .4), (0.56, 0.18, 0.8, .35)
    };

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;

        // Sky gradient
        var sky = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.15, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.85, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.Parse("#070C17"), 0),
                new GradientStop(Color.Parse("#0A1222"), 0.45),
                new GradientStop(Color.Parse("#060A13"), 1)
            }
        };
        ctx.FillRectangle(sky, new Rect(0, 0, w, h));

        // Soft glows (concentric translucent ellipses, no radial-gradient API dependency)
        Glow(ctx, w * 0.86, -h * 0.06, w * 0.30, h * 0.46, Color.Parse("#38BDF8"), 0.0042);
        Glow(ctx, w * 0.10, h * 1.06, w * 0.36, h * 0.50, Color.Parse("#D9A441"), 0.0040);
        Glow(ctx, w * 0.52, h * 0.42, w * 0.24, h * 0.40, Color.Parse("#34D399"), 0.0016);

        // Stars
        var starBrush = new SolidColorBrush(Color.Parse("#DCE6FA"));
        foreach (var s in Stars)
        {
            var b = new SolidColorBrush(Color.Parse("#DCE6FA"), s.A);
            ctx.DrawEllipse(b, null, new Point(s.X * w, s.Y * h), s.R, s.R);
        }

        // Moon
        double mr = Math.Min(w, h) * 0.092;
        var mc = new Point(w * 0.63, h * 0.12);
        Glow(ctx, mc.X, mc.Y, mr * 3.0, mr * 3.0, Color.Parse("#E6E0D0"), 0.0030);
        ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#E9E2D2"), 0.14), null, mc, mr, mr);
        ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#B9B4A8"), 0.12), null, new Point(mc.X + mr * 0.32, mc.Y - mr * 0.18), mr * 0.16, mr * 0.16);
        ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#B9B4A8"), 0.09), null, new Point(mc.X - mr * 0.28, mc.Y + mr * 0.30), mr * 0.22, mr * 0.22);
        ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#B9B4A8"), 0.10), null, new Point(mc.X + mr * 0.22, mc.Y + mr * 0.44), mr * 0.09, mr * 0.09);

        // Pyramids along the bottom
        DrawPyramid(ctx, w * 0.02, h, w * 0.21, h * 0.64, w * 0.40, h, "#221F2B", "#090B12", 0.72);
        DrawPyramid(ctx, w * 0.26, h, w * 0.40, h * 0.72, w * 0.56, h, "#26222E", "#090B12", 0.66);
        DrawPyramid(ctx, w * 0.72, h, w * 0.87, h * 0.79, w * 1.02, h, "#221F2B", "#090B12", 0.56);

        // Golden horizon glow
        Glow(ctx, w * 0.20, h * 1.01, w * 0.40, h * 0.15, Color.Parse("#D9A441"), 0.0030);
    }

    private static void Glow(DrawingContext ctx, double cx, double cy, double rx, double ry, Color color, double alphaPerLayer, int layers = 18)
    {
        for (int i = 0; i < layers; i++)
        {
            double f = 1.0 - i * (0.86 / layers);
            ctx.DrawEllipse(new SolidColorBrush(color, alphaPerLayer), null, new Point(cx, cy), rx * f, ry * f);
        }
    }

    private static void DrawPyramid(DrawingContext ctx, double x1, double yBase, double xApex, double yApex, double x2, double yBase2, string darkHex, string shadeHex, double opacity)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(x1, yBase), true);
            g.LineTo(new Point(xApex, yApex));
            g.LineTo(new Point(x2, yBase2));
            g.EndFigure(true);
        }
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.Parse(darkHex), 0),
                new GradientStop(Color.Parse(shadeHex), 1)
            }
        };
        ctx.DrawGeometry(brush, null, geo);
    }
}
