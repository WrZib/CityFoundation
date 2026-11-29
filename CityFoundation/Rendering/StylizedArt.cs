using System.Windows;
using System.Windows.Media;
using Library.Population;

namespace CityFoundation.Rendering;

/// <summary>Small reusable vector sprites. New simulation modules only need a BuildingKind.</summary>
public static class StylizedArt
{
    public static Drawing Building(BuildingKind kind, int variant, double unit, HousingDetails? housing = null)
    {
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.PushTransform(new ScaleTransform(unit, unit));
            var wall = kind switch { BuildingKind.Home => Color.FromRgb(229, 214, 175), BuildingKind.Workplace => Color.FromRgb(177, 177, 157),
                BuildingKind.School => Color.FromRgb(221, 196, 149), _ => Color.FromRgb(208, 202, 180) };
            var roof = kind switch { BuildingKind.Home => variant % 3 == 0 ? Color.FromRgb(137, 91, 76) : variant % 3 == 1 ? Color.FromRgb(102, 128, 120) : Color.FromRgb(164, 111, 79),
                BuildingKind.Workplace => Color.FromRgb(104, 125, 126), BuildingKind.School => Color.FromRgb(134, 101, 81), _ => Color.FromRgb(109, 124, 146) };
            double height = kind == BuildingKind.Home ? .38 + (variant % 2) * .18 : kind == BuildingKind.Workplace ? .46 : .67;
            if (housing != null) { height = .12 + housing.Floors * .30; wall = Shade(wall, 1 - housing.AppearanceStage * .13); }
            Quad(dc, Brush(66, 75, 63, 44), new(-.23, -.15), new(.53, -.15), new(.53, .55), new(-.23, .55));
            Box(dc, -.34, -.34, .34, .34, height, wall, roof);
            if (kind == BuildingKind.Home && (housing == null || housing.Type == HousingType.Detached))
            {
                Point a = P(-.38, -.38, height), b = P(.38, -.38, height), c = P(.38, .38, height), d = P(-.38, .38, height);
                Point r1 = P(-.38, 0, height + .24), r2 = P(.38, 0, height + .24);
                Polygon(dc, Solid(roof), a, b, r2, r1); Polygon(dc, Solid(Shade(roof, .78)), r1, r2, c, d);
                Polygon(dc, Solid(wall), P(.34, -.34, height), P(.34, .34, height), P(.34, 0, height + .21));
                Box(dc, -.16, -.06, -.07, .04, height + .28, Shade(wall, .85), Shade(roof, .75), height);
            }
            else if (kind == BuildingKind.Workplace)
            {
                Box(dc, .08, .05, .23, .20, height + .30, Shade(wall, .82), roof, height);
                Polygon(dc, Brush(226, 215, 176), P(-.25, -.35, height + .02), P(.04, -.35, height + .02), P(.04, -.05, height + .02), P(-.25, -.05, height + .02));
            }
            else
                Box(dc, -.11, -.11, .11, .11, height + .17, Shade(wall, 1.06), roof, height);
            for (int floor = 0; floor < (housing?.Floors ?? (height > .5 ? 2 : 1)); floor++)
            for (int i = 0; i < 3; i++)
            {
                double at = -.25 + i * .19, z = .13 + floor * (housing != null ? .30 : .24);
                Polygon(dc, Brush(93, 128, 132), P(at, .345, z), P(at + .09, .345, z), P(at + .09, .345, z + .12), P(at, .345, z + .12));
                Polygon(dc, Brush(72, 104, 111), P(.345, at, z), P(.345, at + .09, z), P(.345, at + .09, z + .12), P(.345, at, z + .12));
            }
            if (housing?.Type == HousingType.HighRise)
                for (int floor = 1; floor < housing.Floors; floor++)
                    Box(dc, -.2, .34, .2, .43, floor * .3 + .10, roof, wall, floor * .3 + .06);
            if (housing is { AppearanceStage: > 0 })
                for (int i = 0; i < housing.AppearanceStage * 3; i++)
                    Polygon(dc, Brush(105, 98, 85), P(-.3 + i * .09, .346, .04),
                        P(-.27 + i * .09, .346, .04), P(-.22 + i * .09, .346, .18));
            Polygon(dc, Brush(108, 94, 77), P(-.05, .35, 0), P(.05, .35, 0), P(.05, .35, .19), P(-.05, .35, .19));
            dc.Pop();
        }
        drawing.Freeze(); return drawing;
    }

    public static Drawing Tree(int variant, double unit)
    {
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.PushTransform(new ScaleTransform(unit, unit));
            dc.DrawEllipse(Brush(69, 83, 61, 40), null, new Point(.18, .03), .30, .09);
            dc.DrawLine(new Pen(Brush(112, 101, 76), .055), new Point(), new Point(0, -.48));
            if (variant % 3 == 0)
            {
                Polygon(dc, Brush(77, 112, 99), new(-.25, -.19), new(0, -.98), new(.27, -.19));
                Polygon(dc, Brush(106, 139, 112), new(-.25, -.19), new(0, -.98), new(-.02, -.30));
                Polygon(dc, Brush(133, 155, 121), new(-.18, -.49), new(0, -.98), new(-.02, -.55));
            }
            else
            {
                var green = variant % 3 == 1 ? Color.FromRgb(112, 143, 105) : Color.FromRgb(143, 159, 107);
                dc.DrawEllipse(Solid(Shade(green, .78)), null, new Point(.06, -.49), .28, .24);
                dc.DrawEllipse(Solid(green), null, new Point(-.08, -.63), .26, .24);
                dc.DrawEllipse(Solid(Shade(green, 1.13)), null, new Point(-.10, -.73), .18, .15);
                dc.DrawEllipse(Solid(Shade(green, 1.05)), null, new Point(.11, -.66), .17, .18);
                dc.DrawEllipse(Brush(202, 204, 145, 100), null, new Point(-.14, -.78), .07, .025);
            }
            dc.Pop();
        }
        drawing.Freeze(); return drawing;
    }

    public static Drawing Actor(bool person, bool bus, bool blocked, int dx, int dy, double unit)
    {
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.PushTransform(new ScaleTransform(unit, unit));
            if (person)
            {
                dc.DrawEllipse(Brush(52, 70, 65, 80), null, new Point(.025, .01), .045, .018);
                dc.DrawLine(new Pen(Brush(66, 78, 87), .025), new Point(0, -.055), new Point(0, -.005));
                dc.DrawEllipse(blocked ? Brush(212, 96, 82) : Brush(225, 181, 99), null, new Point(0, -.085), .031, .047);
                dc.DrawEllipse(Brush(232, 211, 172), null, new Point(0, -.145), .027, .028);
                dc.DrawEllipse(Brush(105, 91, 77), null, new Point(-.006, -.162), .027, .013);
            }
            else
            {
                double half = bus ? .22 : .135, across = bus ? .0525 : .0425;
                double x = dx != 0 ? half : across, y = dy != 0 ? half : across;
                Color body = blocked ? Color.FromRgb(202, 107, 86) : bus ? Color.FromRgb(91, 157, 145) : Color.FromRgb(115, 152, 177);
                Box(dc, -x, -y, x, y, bus ? .13 : .085, body, Shade(body, 1.25));
                double h = bus ? .105 : .065;
                if (dx != 0)
                    for (double at = -x + .025; at < x - .025; at += .065)
                        Polygon(dc, Brush(65, 98, 108), P(at, y + .001, h * .45), P(at + .04, y + .001, h * .45), P(at + .04, y + .001, h), P(at, y + .001, h));
                else
                    for (double at = -y + .025; at < y - .025; at += .065)
                        Polygon(dc, Brush(65, 98, 108), P(x + .001, at, h * .45), P(x + .001, at + .04, h * .45), P(x + .001, at + .04, h), P(x + .001, at, h));
                var nose = P(dx * half, dy * half, h);
                dc.DrawEllipse(Brush(245, 224, 164), null, nose, .016, .009);
            }
            dc.Pop();
        }
        drawing.Freeze(); return drawing;
    }
    private static void Box(DrawingContext dc, double x0, double y0, double x1, double y1, double h, Color wall, Color roof, double baseHeight = 0)
    {
        Polygon(dc, Solid(wall), P(x0, y1, baseHeight), P(x1, y1, baseHeight), P(x1, y1, h), P(x0, y1, h));
        Polygon(dc, Solid(Shade(wall, .76)), P(x1, y0, baseHeight), P(x1, y1, baseHeight), P(x1, y1, h), P(x1, y0, h));
        Polygon(dc, Solid(roof), P(x0, y0, h), P(x1, y0, h), P(x1, y1, h), P(x0, y1, h));
    }
    private static void Quad(DrawingContext dc, Brush brush, Point a, Point b, Point c, Point d) => Polygon(dc, brush, P(a.X, a.Y), P(b.X, b.Y), P(c.X, c.Y), P(d.X, d.Y));
    private static Point P(double x, double y, double h = 0) => IsometricProjection.Vector(x, y, h);
    private static void Polygon(DrawingContext dc, Brush brush, params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var shape = geometry.Open()) { shape.BeginFigure(points[0], true, true); for (int i = 1; i < points.Length; i++) shape.LineTo(points[i], true, false); }
        geometry.Freeze(); dc.DrawGeometry(brush, null, geometry);
    }
    private static Color Shade(Color c, double amount) => Color.FromRgb((byte)Math.Min(255, c.R * amount), (byte)Math.Min(255, c.G * amount), (byte)Math.Min(255, c.B * amount));
    private static SolidColorBrush Solid(Color c) { var brush = new SolidColorBrush(c); brush.Freeze(); return brush; }
    private static SolidColorBrush Brush(byte r, byte g, byte b, byte alpha = 255) => Solid(Color.FromArgb(alpha, r, g, b));
}
