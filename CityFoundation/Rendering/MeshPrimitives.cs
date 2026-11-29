using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows;
using System.Windows.Media.Imaging;
using Library.Terrain;

namespace CityFoundation.Rendering;

internal sealed class MeshPrimitives
{
    private sealed record TerrainPalette(Material Material);
    private static readonly Lazy<TerrainPalette> Palette = new(CreatePalette);
    private readonly Dictionary<Color, List<Point3D>> groups = new();
    public int TriangleCount { get; private set; }
    public void Triangle(Point3D a, Point3D b, Point3D c, Color color)
    {
        if (Vector3D.CrossProduct(b - a, c - a).LengthSquared < 1e-18) return;
        if (!groups.TryGetValue(color, out var points)) groups[color] = points = new();
        points.Add(a); points.Add(b); points.Add(c); TriangleCount++;
    }
    public void Quad(Point3D a, Point3D b, Point3D c, Point3D d, Color color) { Triangle(a, b, c, color); Triangle(a, c, d, color); }
    public void Box(double x0, double z0, double x1, double z1, double y0, double y1, Color wall, Color top)
    {
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), Shade(wall, .86));
        Quad(new(x0, y0, z1), new(x0, y1, z1), new(x1, y1, z1), new(x1, y0, z1), wall);
        Quad(new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), Shade(wall, .9));
        Quad(new(x1, y0, z0), new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), Shade(wall, .75));
        Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), top);
    }
    public void Cone(double x, double z, double y, double radius, double height, Color color, int sides = 6)
    {
        for (int i = 0; i < sides; i++)
        {
            double a = i * Math.PI * 2 / sides, b = (i + 1) * Math.PI * 2 / sides;
            Triangle(new(x + Math.Cos(a) * radius, y, z + Math.Sin(a) * radius), new(x, y + height, z), new(x + Math.Cos(b) * radius, y, z + Math.Sin(b) * radius), Shade(color, .82 + .18 * Math.Cos(a)));
        }
    }
    public Model3DGroup Finish(bool terrainPalette = false)
    {
        var result = new Model3DGroup();
        if (terrainPalette)
        {
            var positions = new Point3DCollection(); var uv = new PointCollection();
            foreach (var (color, points) in groups)
            {
                int code = (color.R >> 3) << 11 | (color.G >> 2) << 5 | (color.B >> 3);
                var coordinate = new Point(((code & 255) + .5) / 256, ((code >> 8) + .5) / 256);
                for (int i = 0; i < points.Count; i += 3)
                {
                    var a = points[i]; var b = points[i + 1]; var c = points[i + 2];
                    if (Vector3D.CrossProduct(b - a, c - a).Y < 0) (b, c) = (c, b);
                    positions.Add(a); positions.Add(b); positions.Add(c);
                    uv.Add(coordinate); uv.Add(coordinate); uv.Add(coordinate);
                }
            }
            var mesh = new MeshGeometry3D { Positions = positions, TextureCoordinates = uv };
            mesh.Freeze(); var model = new GeometryModel3D(mesh, Palette.Value.Material); model.Freeze(); result.Children.Add(model);
            result.Freeze(); return result;
        }
        foreach (var (color, points) in groups)
        {
            var mesh = new MeshGeometry3D { Positions = new Point3DCollection(points), TriangleIndices = new Int32Collection(Enumerable.Range(0, points.Count)) }; mesh.Freeze();
            var brush = new SolidColorBrush(color); brush.Freeze(); var material = new DiffuseMaterial(brush); material.Freeze();
            var model = new GeometryModel3D(mesh, material) { BackMaterial = material }; model.Freeze(); result.Children.Add(model);
        }
        result.Freeze(); return result;
    }
    private static TerrainPalette CreatePalette()
    {
        // A shared RGB565 atlas supports continuously blended biomes and water depths without material proliferation.
        const int width = 256; var pixels = new byte[width * width * 4];
        for (int code = 0; code < 65536; code++)
        {
            int at = code * 4; pixels[at] = (byte)((code & 31) * 255 / 31);
            pixels[at + 1] = (byte)(((code >> 5) & 63) * 255 / 63);
            pixels[at + 2] = (byte)((code >> 11) * 255 / 31); pixels[at + 3] = 255;
        }
        var bitmap = BitmapSource.Create(width, width, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4); bitmap.Freeze();
        var brush = new ImageBrush(bitmap) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1) };
        brush.Freeze(); var material = new DiffuseMaterial(brush); material.Freeze(); return new(material);
    }
    public static Color Shade(Color color, double scale) => Color.FromRgb((byte)Math.Clamp(color.R * scale, 0, 255), (byte)Math.Clamp(color.G * scale, 0, 255), (byte)Math.Clamp(color.B * scale, 0, 255));
    public static List<TerrainPoint> ClipRectangle(TerrainFace face, double x0, double y0, double x1, double y1)
    {
        List<TerrainPoint> points = [face.A, face.B, face.C];
        points = Clip(points, p => p.X - x0); points = Clip(points, p => x1 - p.X); points = Clip(points, p => p.Y - y0); return Clip(points, p => y1 - p.Y);
    }
    public static List<TerrainPoint> Clip(List<TerrainPoint> points, Func<TerrainPoint, double> signedDistance)
    {
        var result = new List<TerrainPoint>(); if (points.Count == 0) return result;
        var previous = points[^1]; double before = signedDistance(previous);
        foreach (var point in points)
        {
            double after = signedDistance(point);
            if ((before >= 0) != (after >= 0)) result.Add(TerrainPoint.Lerp(previous, point, before / (before - after)));
            if (after >= 0) result.Add(point); previous = point; before = after;
        }
        return result;
    }
    public static double? RayTriangle(Point3D origin, Vector3D direction, Point3D a, Point3D b, Point3D c)
    {
        var ab = b - a; var ac = c - a; var p = Vector3D.CrossProduct(direction, ac); double determinant = Vector3D.DotProduct(ab, p);
        if (Math.Abs(determinant) < 1e-10) return null;
        double inverse = 1 / determinant; var t = origin - a; double u = Vector3D.DotProduct(t, p) * inverse; if (u < -1e-8 || u > 1 + 1e-8) return null;
        var q = Vector3D.CrossProduct(t, ab); double v = Vector3D.DotProduct(direction, q) * inverse; if (v < -1e-8 || u + v > 1 + 1e-8) return null;
        double distance = Vector3D.DotProduct(ac, q) * inverse; return distance >= 0 ? distance : null;
    }
    public static double? RayBox(Point3D origin, Vector3D direction, Rect3D box)
    {
        double near = 0, far = double.PositiveInfinity;
        if (!Axis(origin.X, direction.X, box.X, box.X + box.SizeX) || !Axis(origin.Y, direction.Y, box.Y, box.Y + box.SizeY) || !Axis(origin.Z, direction.Z, box.Z, box.Z + box.SizeZ)) return null;
        return near;
        bool Axis(double p, double d, double low, double high)
        {
            if (Math.Abs(d) < 1e-12) return p >= low && p <= high;
            double a = (low - p) / d, b = (high - p) / d; if (a > b) (a, b) = (b, a); near = Math.Max(near, a); far = Math.Min(far, b); return far >= near;
        }
    }
}
