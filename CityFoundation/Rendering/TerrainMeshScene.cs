using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Library.Models;
using Library.Population;
using Library.Terrain;

namespace CityFoundation.Rendering;

/// <summary>Experimental orthographic height-field renderer. All game-facing positions remain X/Y construction cells.</summary>
public sealed partial class TerrainMeshScene : IDisposable
{
    private readonly Canvas host;
    public Viewport3D View { get; } = new() { IsHitTestVisible = false, ClipToBounds = false };
    public TerrainHeightField Field { get; private set; } = null!;
    private readonly OrthographicCamera camera = new() { NearPlaneDistance = .1, FarPlaneDistance = 100000 };
    private readonly ModelVisual3D terrainVisual = new(),
    roadVisual = new(),
    buildingVisual = new(),
    natureVisual = new(),
    resourceVisual = new(),
    overlayVisual = new();
    private readonly ModelVisual3D incidentGround = new();
    private readonly CancellationTokenSource shutdown = new();
    private readonly CancellationToken lifetime;
    private readonly World world;
    private List<Patch> visible = new();
    private Dictionary<(int X, int Y), Patch> visibleLookup = new();
    private Point3D target;
    private Vector pan;
    private double width, height;
    private bool disposed, grid;
    private bool resourcesVisible;
    private long roadRevision = -1, cityRevision = -1;
    private Task pending = Task.CompletedTask;
    private Exception? lastFailure;
    private RoadCell? hovered;
    private bool hoverBlocked;
    private Guid? selected;
    private IReadOnlyList<RoadCell>? previewRoute;
    private static readonly Vector3D Right = new(1 / Math.Sqrt(2), 0, -1 / Math.Sqrt(2));
    private static readonly Vector3D Up = new(-1 / Math.Sqrt(6), 2 / Math.Sqrt(6), -1 / Math.Sqrt(6));
    private static readonly Vector3D Eye = new(1 / Math.Sqrt(3), 1 / Math.Sqrt(3), 1 / Math.Sqrt(3));
    private const double BasePixels = 2.5;
    public double Zoom { get; private set; } = 1;
    public int TerrainTriangles { get; private set; }
    public double MaximumVisibleError { get; private set; }
    public double LastBuildMilliseconds { get; private set; }
    public event Action<Exception>? Failed;
    public Task WhenIdle => pending;
    public bool IsUpdating => !pending.IsCompleted;
    private double Pixels => BasePixels * Zoom * Math.Sqrt(1.5);
    private double MetersPerUnit => world.CellSizeMeters * 5;
    private sealed record Patch(TerrainMeshPatch Mesh, List<TerrainFace> Water, Rect3D Bounds, Model3DGroup Model, int Triangles)
    {
        public long EstimatedBytes => 16384L + Mesh.Faces.Count * 384L + Water.Count * 256L;
    }
    public TerrainMeshScene(Canvas host, World world, CancellationToken lifetime)
    {
        this.host = host; this.world = world; this.lifetime = lifetime; View.Camera = camera;
        View.Children.Add(terrainVisual);
        View.Children.Add(roadVisual);
        View.Children.Add(buildingVisual);
        View.Children.Add(natureVisual);
        View.Children.Add(resourceVisual);
        View.Children.Add(overlayVisual);
        View.Children.Add(new ModelVisual3D { Content = new AmbientLight(Colors.White) });
        View.Children.Add(incidentGround);
        Panel.SetZIndex(View, 0); host.Children.Add(View); Resize();
    }
    public async Task InitializeAsync()
    {
        var field = await Task.Run(() => new TerrainHeightField(world, lifetime), lifetime);
        await host.Dispatcher.InvokeAsync(() =>
        {
            Field = field;
            Focus(new(world.TotalCellWidth / 10.0, world.TotalCellHeight / 10.0), 1, default);
        });
        var overview = await Task.Run(() =>
        {
            var patches = new Dictionary<(int X, int Y), Patch>(); var batch = new MeshPrimitives();
            for (int x = 0; x * 128 < Field.Width; x++) for (int y = 0; y * 128 < Field.Height; y++)
                {
                    lifetime.ThrowIfCancellationRequested(); shutdown.Token.ThrowIfCancellationRequested();
                    patches[(x, y)] = BuildPatch(x, y, -1, shutdown.Token, batch);
                }
            return (Patches: patches, Model: batch.Finish(true));
        });
        await host.Dispatcher.InvokeAsync(() =>
        {
            if (disposed) return;
            overviewPatches = overview.Patches; overviewModel = overview.Model; OverviewTriangles = overviewPatches.Values.Sum(p => p.Triangles);
            CameraChanged();
        });
        await pending;
        if (lastFailure != null) throw new InvalidOperationException("Не удалось построить объёмный рельеф. Можно вернуться к плоскому виду через меню «Вид».", lastFailure);
    }
    public void Dispose()
    {
        disposed = true; shutdown.Cancel(); host.Children.Remove(View);
        View.Children.Clear(); cache.Clear(); overviewPatches.Clear(); visible.Clear(); visibleLookup.Clear(); terrainRoot.Children.Clear();
    }
    public void Resize()
    {
        width = Math.Max(1, host.ActualWidth); height = Math.Max(1, host.ActualHeight);
        View.Width = width; View.Height = height;
        if (Field != null) CameraChanged();
    }
    public void Focus(MapPosition position, double zoom, Thickness insets)
    {
        Zoom = Math.Clamp(zoom, .3, 24);
        target = new(position.X, SurfaceHeight(position.X, position.Y), position.Y);
        pan = new((insets.Left - insets.Right) / 2, (insets.Top - insets.Bottom) / 2);
        CameraChanged();
    }
    public void FocusCity(Thickness insets)
    {
        if (world.City.Buildings.Count == 0) return;
        var points = world.City.Buildings.Select(b => new Point3D(b.Cell.X + .5, SurfaceHeight(b.Cell.X + .5, b.Cell.Y + .5), b.Cell.Y + .5)).ToArray();
        double x0 = points.Min(p => Vector3D.DotProduct((Vector3D)p, Right)), x1 = points.Max(p => Vector3D.DotProduct((Vector3D)p, Right));
        double y0 = points.Min(p => Vector3D.DotProduct((Vector3D)p, Up)), y1 = points.Max(p => Vector3D.DotProduct((Vector3D)p, Up));
        double scale = Math.Min(Math.Max(100, width - insets.Left - insets.Right) / (x1 - x0 + 12), Math.Max(100, height - insets.Top - insets.Bottom) / (y1 - y0 + 12));
        Focus(new(points.Average(p => p.X), points.Average(p => p.Z)), scale / (BasePixels * Math.Sqrt(1.5)), insets);
    }
    public void FocusHill(Thickness insets)
    {
        double best = double.NegativeInfinity; Point point = new(world.TotalCellWidth / 2.0, world.TotalCellHeight / 2.0);
        for (int x = 64; x < Field.Width - 64; x += 32) for (int y = 64; y < Field.Height - 64; y += 32)
            {
                if (Field.IsWater(x, y) || Field.IsWater(x - 64, y) || Field.IsWater(x + 64, y) || Field.IsWater(x, y - 64) || Field.IsWater(x, y + 64)) continue;
                double h = Field.GroundHeight(x, y), score = h - (Field.GroundHeight(x - 64, y) + Field.GroundHeight(x + 64, y) + Field.GroundHeight(x, y - 64) + Field.GroundHeight(x, y + 64)) / 4;
                if (score > best) { best = score; point = new(x, y); }
            }
        Focus(new(point.X / 5, point.Y / 5), 4, insets);
    }
    public void Pan(Vector delta) { pan += delta; CameraChanged(); }
    public void ZoomAt(Point screen, double factor)
    {
        var point = PickGround(screen); double next = Math.Clamp(Zoom * factor, .3, 24); Zoom = next;
        if (point is { } p) { var after = Project(p); pan += screen - after; }
        CameraChanged();
    }
    public Point Project(Point3D point)
    {
        var delta = point - target;
        return new(width / 2 + pan.X + Vector3D.DotProduct(delta, Right) * Pixels, height / 2 + pan.Y - Vector3D.DotProduct(delta, Up) * Pixels);
    }
    public Point GroundToView(Point ground)
    {
        double x = ground.X / BasePixels, y = ground.Y / BasePixels; return Project(new(x, SurfaceHeight(x, y), y));
    }
    public Point ViewToGround(Point screen) => PickGround(screen) is { } p ? new(p.X * BasePixels, p.Z * BasePixels) : new(double.NaN, double.NaN);
    private (Point3D Origin, Vector3D Direction) Ray(Point screen)
    {
        var center = target + Right * ((screen.X - width / 2 - pan.X) / Pixels) - Up * ((screen.Y - height / 2 - pan.Y) / Pixels);
        return (center + Eye * 10000, -Eye);
    }
    public Point3D? PickGround(Point screen)
    {
        var ray = Ray(screen); double nearest = double.PositiveInfinity; Point3D? result = null;
        foreach (var patch in visible)
        {
            if (MeshPrimitives.RayBox(ray.Origin, ray.Direction, patch.Bounds) is not { } box || box > nearest) continue;
            foreach (var face in patch.Mesh.Faces.Concat(patch.Water))
            {
                var distance = MeshPrimitives.RayTriangle(ray.Origin, ray.Direction, Convert(face.A), Convert(face.B), Convert(face.C));
                if (distance is { } t && t < nearest) { nearest = t; result = ray.Origin + ray.Direction * t; }
            }
        }
        return result;
    }
    public double SurfaceHeight(double x, double y)
    {
        if (Field == null) return 0;
        double px = Math.Clamp(x * 5, 0, Field.Width), py = Math.Clamp(y * 5, 0, Field.Height);
        visibleLookup.TryGetValue(((int)px / 128, (int)py / 128), out var patch);
        double ground = patch == null ? Field.GroundHeight(px, py) : patch.Mesh.HeightAt(px, py);
        return (Field.IsWater(px, py) ? Math.Max(ground, Field.WaterLevel(px, py)) : ground) / MetersPerUnit;
    }
    private Point3D Convert(TerrainPoint p, double offset = 0) => new(p.X / 5, p.Height / MetersPerUnit + offset, p.Y / 5);
    private void CameraChanged()
    {
        camera.Width = width / Pixels; var center = target - Right * (pan.X / Pixels) + Up * (pan.Y / Pixels);
        camera.Position = center + Eye * 10000; camera.LookDirection = -Eye; camera.UpDirection = new(0, 1, 0);
        if (Field != null && overviewModel != null && !disposed) RefreshTerrainSelection();
    }
    private Patch BuildPatch(int x, int y, int level, CancellationToken token, MeshPrimitives? overviewBatch = null)
    {
        var mesh = level < 0 ? TerrainMeshBuilder.BuildOverview(Field, x, y) : TerrainMeshBuilder.Build(Field, x, y, level == 1 ? 1 : .5, token);
        var batch = new MeshPrimitives(); var water = new List<TerrainFace>();
        foreach (var face in mesh.Faces)
        {
            var a = Convert(face.A); var b = Convert(face.B); var c = Convert(face.C); var normal = Vector3D.CrossProduct(b - a, c - a); normal.Normalize(); if (normal.Y < 0) normal = -normal;
            var sun = new Vector3D(-.6, .65, -.46); sun.Normalize(); double light = .55 + .6 * Math.Max(0, Vector3D.DotProduct(normal, sun));
            double cx = (face.A.X + face.B.X + face.C.X) / 3, cy = (face.A.Y + face.B.Y + face.C.Y) / 3;
            var pigment = Field.MaterialAt(cx, cy); var color = Color.FromRgb(pigment.R, pigment.G, pigment.B);
            color = MeshPrimitives.Shade(color, Math.Round(light * 64) / 64); batch.Triangle(a, b, c, color); overviewBatch?.Triangle(a, b, c, color);
            TerrainPoint wet;
            if (Field.IsWater(face.A.X, face.A.Y)) wet = face.A;
            else if (Field.IsWater(face.B.X, face.B.Y)) wet = face.B;
            else if (Field.IsWater(face.C.X, face.C.Y)) wet = face.C;
            else continue;
            double levelHeight = Field.WaterLevel(wet.X, wet.Y);
            var clipped = MeshPrimitives.Clip([face.A, face.B, face.C], p => levelHeight - p.Height - .01);
            for (int i = 1; i + 1 < clipped.Count; i++) water.Add(new(clipped[0] with { Height = levelHeight }, clipped[i] with { Height = levelHeight }, clipped[i + 1] with { Height = levelHeight }));
        }
        foreach (var face in water)
        {
            var a = Convert(face.A); var b = Convert(face.B); var c = Convert(face.C);
            double cx = (face.A.X + face.B.X + face.C.X) / 3, cy = (face.A.Y + face.B.Y + face.C.Y) / 3;
            double depth = Math.Clamp((face.A.Height - Field.GroundHeight(cx, cy)) / 8, 0, 1);
            var color = Color.FromRgb((byte)(116 - depth * 40), (byte)(175 - depth * 31), (byte)(177 - depth * 21));
            batch.Triangle(a, b, c, color); overviewBatch?.Triangle(a, b, c, color);
        }
        double low = mesh.MinimumHeight / MetersPerUnit, high = Math.Max(mesh.MaximumHeight, water.Count == 0 ? mesh.MaximumHeight : water.Max(f => f.A.Height)) / MetersPerUnit;
        return new(mesh, water, new Rect3D(x * 128 / 5.0, low, y * 128 / 5.0, Math.Min(128, Field.Width - x * 128) / 5, Math.Max(.001, high - low), Math.Min(128, Field.Height - y * 128) / 5), batch.Finish(true), batch.TriangleCount);
    }
    public void SetResourcesVisible(bool visible)
    {
        resourcesVisible = visible;
        RebuildResources();
    }
}
