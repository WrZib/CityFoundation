using System.Windows;
using System.Windows.Media;
using Library.Incidents;
using Library.Models;

namespace CityFoundation.Rendering;

/// <summary>Visible forest patches only. Sprites are frozen, patches cached; no tree simulation objects.</summary>
public sealed class NatureMapLayer : FrameworkElement
{
    private const int Patch = 128, Spacing = 12;
    private readonly World world;
    private readonly double pixel;
    private readonly VisualCollection visuals;
    private readonly Dictionary<(int X, int Y), DrawingVisual> cache = new();
    private readonly HashSet<RoadCell> occupied = new();
    private readonly Drawing[] trees;
    private long roadRevision = -1, treeFallRevision = -1;
    private int buildingCount = -1;
    private Rect view;
    private bool detail;
    private (int X0, int Y0, int X1, int Y1)? previous;
    public NatureMapLayer(World world, double pixel)
    {
        this.world = world; this.pixel = pixel; visuals = new VisualCollection(this);
        trees = Enumerable.Range(0, 3).Select(i => StylizedArt.Tree(i, pixel * 5)).ToArray();
        RefreshObstacles();
    }
    protected override int VisualChildrenCount => visuals.Count;
    protected override Visual GetVisualChild(int index) => visuals[index];
    internal TornadoTree? PickTornadoTree(Point point)
    {
        for (int i = visuals.Count - 1; i >= 0; i--)
            if (IncidentTreeArt.Pick((DrawingVisual)visuals[i], point) is { } tree) return tree;
        return null;
    }
    public void SetDetail(bool enabled) { if (detail == enabled) return; detail = enabled; previous = null; UpdatePatches(); }
    public void SetView(Rect groundBounds) { view = groundBounds; UpdatePatches(); }
    public void RefreshObstacles()
    {
        if (roadRevision == world.RoadNetwork.Revision && buildingCount == world.City.Buildings.Count &&
            treeFallRevision == world.City.Incidents.TreeFallRevision) return;
        roadRevision = world.RoadNetwork.Revision; buildingCount = world.City.Buildings.Count;
        treeFallRevision = world.City.Incidents.TreeFallRevision;
        occupied.Clear();
        foreach (var road in world.Roads) occupied.Add(road.Cell);
        foreach (var building in world.City.Buildings) occupied.Add(building.Cell);
        cache.Clear(); previous = null; UpdatePatches();
    }
    private void UpdatePatches()
    {
        if (!detail || view.IsEmpty || view.Width == 0) { visuals.Clear(); return; }
        double span = Patch * pixel;
        var region = (X0: Math.Max(0, (int)(view.Left / span)), Y0: Math.Max(0, (int)(view.Top / span)),
            X1: Math.Min((world.TotalCellWidth - 1) / Patch, (int)(view.Right / span)),
            Y1: Math.Min((world.TotalCellHeight - 1) / Patch, (int)(view.Bottom / span)));
        if (previous == region) return;
        previous = region; visuals.Clear();
        // Keep only a small neighbourhood of recent patches; panning never accumulates a world of sprites.
        foreach (var key in cache.Keys.Where(k => k.X < region.X0 - 2 || k.X > region.X1 + 2 || k.Y < region.Y0 - 2 || k.Y > region.Y1 + 2).ToArray()) cache.Remove(key);
        for (int x = region.X0; x <= region.X1; x++)
        for (int y = region.Y0; y <= region.Y1; y++)
        {
            if (!cache.TryGetValue((x, y), out var visual)) cache[(x, y)] = visual = CreatePatch(x, y);
            visuals.Add(visual);
        }
    }
    private DrawingVisual CreatePatch(int px, int py)
    {
        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        // Iterate back to front within a patch. Trees beside buildings/roads are omitted.
        var candidates = new List<(int X, int Y, int Variant)>();
        for (int x = px * Patch; x < Math.Min((px + 1) * Patch, world.TotalCellWidth); x += Spacing)
        for (int y = py * Patch; y < Math.Min((py + 1) * Patch, world.TotalCellHeight); y += Spacing)
        {
            int gx = x + (int)(PainterlyTerrain.Hash(x, y, world.Seed) * 8), gy = y + (int)(PainterlyTerrain.Hash(y, x, world.Seed ^ 31) * 8);
            if (world.GetCell(gx, gy) is not { } cell || cell.Terrain is TerrainType.Water or TerrainType.Mountains || cell.Slope > 28) continue;
            double chance = cell.Terrain == TerrainType.Forest ? .88 : cell.Terrain == TerrainType.Hills ? .06 : .018;
            if (PainterlyTerrain.Hash(gx, gy, world.Seed ^ 97) > chance) continue;
            int cx = gx / 5, cy = gy / 5;
            bool blocked = false;
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (occupied.Contains(new(cx + dx, cy + dy))) blocked = true;
            if (!blocked) candidates.Add((gx, gy, (int)(PainterlyTerrain.Hash(gx, gy, 91) * 3) % 3));
        }
        candidates.Sort((a, b) => (a.X + a.Y).CompareTo(b.X + b.Y));
        foreach (var tree in candidates)
        {
            if (world.City.Incidents.RemovedGeneratedTrees.Contains(new(tree.X, tree.Y))) continue;
            var fall = world.City.Incidents.GeneratedTreeFallDirection(tree.X, tree.Y, world.Seed);
            var matrix = IncidentTreeArt.SpriteTransform(fall);
            matrix.Translate(tree.X * pixel, tree.Y * pixel);
            if (fall.HasValue)
                IncidentTreeArt.Register(visual, new(new(tree.X, tree.Y), (TreeModelType)tree.Variant), matrix, trees[tree.Variant].Bounds);
            dc.PushTransform(new MatrixTransform(matrix)); dc.DrawDrawing(trees[tree.Variant]); dc.Pop();
        }
        return visual;
    }
}
