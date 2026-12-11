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
                BuildingKind.School => Color.FromRgb(221, 196, 149), BuildingKind.MedicalClinic or BuildingKind.MedicalHospital => Color.FromRgb(200, 220, 230),
                //цвета стен коммерческих зданий
                BuildingKind.Shop => Color.FromRgb(234, 220, 190), BuildingKind.Cafe => Color.FromRgb(214, 192, 158),
                BuildingKind.GasStation => Color.FromRgb(228, 224, 212),
                //цвета стен предприятий стройиндустрии
                BuildingKind.CementPlant => Color.FromRgb(190, 190, 184), BuildingKind.ConcretePlant => Color.FromRgb(176, 182, 188),
                BuildingKind.BrickFactory => Color.FromRgb(176, 108, 86), BuildingKind.ConstructionCompany => Color.FromRgb(214, 198, 160),
                _ => Color.FromRgb(208, 202, 180) };
            var roof = kind switch { BuildingKind.Home => variant % 3 == 0 ? Color.FromRgb(137, 91, 76) : variant % 3 == 1 ? Color.FromRgb(102, 128, 120) : Color.FromRgb(164, 111, 79),
                BuildingKind.Workplace => Color.FromRgb(104, 125, 126), BuildingKind.School => Color.FromRgb(134, 101, 81),
                //цвета крыш коммерческих зданий
                BuildingKind.Shop => Color.FromRgb(191, 86, 72), BuildingKind.Cafe => Color.FromRgb(124, 84, 58),
                BuildingKind.GasStation => Color.FromRgb(196, 74, 66),
                //цвета крыш предприятий стройиндустрии
                BuildingKind.CementPlant => Color.FromRgb(112, 122, 130), BuildingKind.ConcretePlant => Color.FromRgb(94, 108, 120),
                BuildingKind.BrickFactory => Color.FromRgb(104, 82, 72), BuildingKind.ConstructionCompany => Color.FromRgb(84, 122, 140),
                _ => Color.FromRgb(109, 124, 146) };
            double height = kind switch
            {
                BuildingKind.Home => .38 + (variant % 2) * .18,
                BuildingKind.Workplace => .46,
                BuildingKind.Shop => .38,
                BuildingKind.Cafe => .40,
                BuildingKind.GasStation => .14,
                BuildingKind.CementPlant => .50,
                BuildingKind.ConcretePlant => .48,
                BuildingKind.BrickFactory => .46,
                BuildingKind.ConstructionCompany => .42,
                _ => .67
            };
            if (housing != null) { height = .12 + housing.Floors * .30; wall = Shade(wall, 1 - housing.AppearanceStage * .13); }
            Quad(dc, Brush(66, 75, 63, 44), new(-.23, -.15), new(.53, -.15), new(.53, .55), new(-.23, .55));
            if (kind is not (BuildingKind.BusStop or BuildingKind.GasStation)) Box(dc, -.34, -.34, .34, .34, height, wall, roof);
            if (kind == BuildingKind.Airport)
            {
                Polygon(dc, Brush(79, 91, 96), P(-.43, -.40, .004), P(-.23, -.40, .004), P(-.23, .39, .004), P(-.43, .39, .004));
                for (double at = -.34; at < .34; at += .20)
                    Polygon(dc, Brush(235, 226, 190), P(-.34, at, .008), P(-.32, at, .008), P(-.32, at + .10, .008), P(-.34, at + .10, .008));
                Box(dc, -.15, -.08, .20, .20, .44, Color.FromRgb(194, 205, 201), Color.FromRgb(80, 119, 133));
                Box(dc, .17, -.12, .28, .12, .78, Color.FromRgb(206, 211, 199), Color.FromRgb(93, 128, 138));
            }
            else if (kind == BuildingKind.Seaport)
            {
                Polygon(dc, Brush(102, 120, 122), P(-.43, -.38, .005), P(-.26, -.38, .005), P(-.26, .40, .005), P(-.43, .40, .005));
                Box(dc, -.06, -.06, .01, .02, .72, Color.FromRgb(174, 137, 83), Color.FromRgb(174, 137, 83));
                Polygon(dc, Brush(197, 149, 83), P(-.34, -.04, .72), P(-.34, .00, .72), P(.19, .00, .40), P(.19, -.04, .40));
                Polygon(dc, Brush(197, 149, 83), P(.14, .00, .40), P(.23, .00, .40), P(.23, .14, .05), P(.14, .14, .05));
            }
            else if (kind == BuildingKind.BusStop)
            {
                var shelter = Brush(55, 119, 142); var glass = Brush(119, 186, 195, 175);
                Box(dc, -.27, -.10, .27, .02, .10, Color.FromRgb(55, 119, 142), Color.FromRgb(55, 119, 142));
                Polygon(dc, glass, P(-.24, -.09, .11), P(.24, -.09, .11), P(.24, -.09, .42), P(-.24, -.09, .42));
                Polygon(dc, Brush(56, 103, 116), P(-.30, -.15, .41), P(.30, -.15, .41), P(.30, .15, .41), P(-.30, .15, .41));
                dc.DrawEllipse(Brush(229, 184, 70), null, new Point(0, -.06), .12, .12);
            }
            else if (kind == BuildingKind.TransitControlCenter)
            {
                Box(dc, -.30, -.30, .30, .30, .62, Color.FromRgb(138, 158, 162), Color.FromRgb(65, 101, 114));
                Polygon(dc, Brush(229, 184, 70), P(-.13, -.34, .63), P(.13, -.34, .63), P(.13, .34, .63), P(-.13, .34, .63));
            }
            else if (kind == BuildingKind.Home && (housing == null || housing.Type == HousingType.Detached))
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
            //отдельный вид для магазина: навес и вывеска
            else if (kind == BuildingKind.Shop)
            {
                Box(dc, -.36, .34, .36, .42, .35, Color.FromRgb(191, 86, 72), Color.FromRgb(214, 112, 96), .31);
                Polygon(dc, Brush(244, 226, 160), P(-.22, .35, .25), P(.22, .35, .25), P(.22, .35, .31), P(-.22, .35, .31));
            }
            //отдельный вид для кафе: навес и вывеска
            else if (kind == BuildingKind.Cafe)
            {
                Box(dc, -.32, .34, .30, .42, .37, Color.FromRgb(124, 84, 58), Color.FromRgb(146, 104, 76), .33);
                Box(dc, -.10, .40, .14, .44, .46, Color.FromRgb(232, 196, 120), Color.FromRgb(204, 160, 82), .37);
            }
            //отдельный вид для заправки: павильон, колонка и навес
            else if (kind == BuildingKind.GasStation)
            {
                Box(dc, -.32, -.28, -.04, .10, .14, wall, roof);
                Box(dc, -.30, .18, -.24, .24, .44, Color.FromRgb(186, 190, 194), Color.FromRgb(186, 190, 194));
                Box(dc, .22, .18, .28, .24, .44, Color.FromRgb(186, 190, 194), Color.FromRgb(186, 190, 194));
                Box(dc, -.34, -.30, .34, .30, .50, Color.FromRgb(196, 74, 66), Color.FromRgb(214, 96, 86), .44);
                Box(dc, .08, -.04, .18, .06, .20, Color.FromRgb(220, 224, 228), Color.FromRgb(196, 74, 66));
            }
            //цементный завод: корпус и два силоса
            else if (kind == BuildingKind.CementPlant)
            {
                Box(dc, -.30, -.30, -.14, -.14, .76, Color.FromRgb(188, 192, 194), roof);
                Box(dc, -.06, -.30, .10, -.14, .88, Color.FromRgb(188, 192, 194), roof);
            }
            //бетонный завод: высокая башня и бункер
            else if (kind == BuildingKind.ConcretePlant)
            {
                Box(dc, -.28, -.30, -.08, -.10, .78, Color.FromRgb(170, 176, 180), roof);
                Box(dc, .02, -.28, .26, -.08, .62, Color.FromRgb(206, 194, 162), Color.FromRgb(160, 146, 112));
            }
            //кирпичный завод: корпус и труба
            else if (kind == BuildingKind.BrickFactory)
            {
                Box(dc, .18, -.28, .28, -.18, .82, Color.FromRgb(146, 84, 68), Color.FromRgb(96, 76, 68));
            }
            //строительная организация: корпус и башенный кран
            else if (kind == BuildingKind.ConstructionCompany)
            {
                var crane = Color.FromRgb(230, 180, 60);
                Box(dc, -.30, -.26, -.24, -.20, .78, crane, crane);
                Box(dc, -.30, -.26, .28, -.22, .78, crane, Shade(crane, 1.1), .74);
            }
            else
                Box(dc, -.11, -.11, .11, .11, height + .17, Shade(wall, 1.06), roof, height);
            if (kind is BuildingKind.MedicalClinic or BuildingKind.MedicalHospital)
            {
                var crossColor = Color.FromRgb(220, 50, 50);
                Polygon(dc, Solid(crossColor), P(-.1, -.1, height + .01), P(.1, -.1, height + .01), P(.1, .1, height + .01), P(-.1, .1, height + .01));
            }
            for (int floor = 0; kind is not (BuildingKind.Airport or BuildingKind.Seaport or BuildingKind.BusStop or BuildingKind.TransitControlCenter or BuildingKind.GasStation) && floor < (housing?.Floors ?? (height > .5 ? 2 : 1)); floor++)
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
            if (kind is not (BuildingKind.Airport or BuildingKind.Seaport or BuildingKind.BusStop or BuildingKind.TransitControlCenter or BuildingKind.GasStation))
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

    public static Drawing Actor(bool person, bool bus, bool blocked, int dx, int dy, double unit, bool aircraft = false, bool ship = false,
        bool fireTruck = false, bool policeCar = false
        )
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
            else if (aircraft || ship)
            {
                if (dx == 0 && dy == 0) dx = 1;
                Point M(double forward, double side, double height) => P(dx * forward - dy * side, dy * forward + dx * side, height);
                if (aircraft)
                {
                    var shadow = Brush(48, 65, 69, 65); var fuselage = Brush(224, 231, 220); var wings = Brush(88, 161, 197);
                    Polygon(dc, shadow, M(-.30, -.025, .02), M(.21, -.025, .02), M(.31, 0, .02), M(.21, .025, .02), M(-.30, .025, .02));
                    Polygon(dc, wings, M(-.10, -.25, .92), M(.02, -.25, .92), M(.14, -.035, .92), M(.14, .035, .92), M(.02, .25, .92), M(-.10, .25, .92), M(-.19, .035, .92), M(-.19, -.035, .92));
                    Polygon(dc, fuselage, M(-.31, -.027, .94), M(.22, -.027, .94), M(.33, 0, .94), M(.22, .027, .94), M(-.31, .027, .94));
                    Polygon(dc, wings, M(-.27, -.12, .95), M(-.18, -.12, .95), M(-.12, -.025, .95), M(-.12, .025, .95), M(-.18, .12, .95), M(-.27, .12, .95), M(-.30, .025, .95), M(-.30, -.025, .95));
                }
                else
                {
                    Polygon(dc, Brush(53, 119, 147, 80), M(-.30, -.18, .015), M(.23, -.15, .015), M(.34, 0, .015), M(.23, .15, .015), M(-.30, .18, .015));
                    Polygon(dc, Brush(238, 233, 209), M(-.23, -.13, .07), M(.15, -.11, .07), M(.23, 0, .07), M(.15, .11, .07), M(-.23, .13, .07));
                    Polygon(dc, Brush(96, 155, 174), M(-.04, -.08, .08), M(.12, -.07, .08), M(.12, .07, .08), M(-.04, .08, .08));
                    dc.DrawLine(new Pen(Brush(197, 149, 83), .035), M(-.02, 0, .08), M(-.02, 0, .45));
                }
            }
            else
            {
                double half = bus ? .22 : fireTruck ? .19 : .135, across = bus ? .0525 : fireTruck ? .05 : .0425;
                double x = dx != 0 ? half : across, y = dy != 0 ? half : across;
                Color body = blocked ? Color.FromRgb(202, 107, 86)
                    : fireTruck ? Color.FromRgb(210, 46, 42)
                    : policeCar ? Color.FromRgb(42, 92, 180)
                    : bus ? Color.FromRgb(91, 157, 145)
                    : Color.FromRgb(115, 152, 177);
                Box(dc, -x, -y, x, y, bus ? .13 : fireTruck ? .12 : .085, body, Shade(body, 1.25));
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
