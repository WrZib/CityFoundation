using Library.Models;

namespace Library.Terrain;

public readonly record struct TerrainPoint(double X, double Y, double Height)
{
    public static TerrainPoint Lerp(TerrainPoint a, TerrainPoint b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Height + (b.Height - a.Height) * t);
}
public readonly record struct TerrainPigment(byte R, byte G, byte B);
public readonly record struct TerrainFace(TerrainPoint A, TerrainPoint B, TerrainPoint C)
{
    public double Interpolate(double x, double y)
    {
        double area = (B.Y - C.Y) * (A.X - C.X) + (C.X - B.X) * (A.Y - C.Y);
        double a = ((B.Y - C.Y) * (x - C.X) + (C.X - B.X) * (y - C.Y)) / area;
        double b = ((C.Y - A.Y) * (x - C.X) + (A.X - C.X) * (y - C.Y)) / area;
        return a * A.Height + b * B.Height + (1 - a - b) * C.Height;
    }
    public bool Contains(double x, double y)
    {
        double Cross(TerrainPoint a, TerrainPoint b) => (b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X);
        double p = Cross(A, B), q = Cross(B, C), r = Cross(C, A);
        return p >= -1e-8 && q >= -1e-8 && r >= -1e-8 || p <= 1e-8 && q <= 1e-8 && r <= 1e-8;
    }
}

/// <summary>Absolute bed/surface elevations for new worlds; a temporary graded display shoreline for legacy depth-only snapshots.</summary>
public sealed class TerrainHeightField
{
    private readonly World world;
    public WaterTopology Water { get; }
    private readonly bool absoluteWater;
    private readonly double lowestWater, highestWater;
    private readonly Dictionary<(int X, int Y), (double Min, double Max, bool Water)> ranges = new();
    private const int SurfaceStep = 8;
    private readonly float[,] surface;
    private readonly bool[,] wetNodes;
    private readonly uint[,] pigments;
    public double Width => world.TotalCellWidth - 1;
    public double Height => world.TotalCellHeight - 1;
    public double CellMeters => world.CellSizeMeters;
    public TerrainHeightField(World world, CancellationToken token = default)
    {
        this.world = world;
        absoluteWater = world.WaterBodies.Count > 0; Water = new WaterTopology(world, token);
        lowestWater = Water.Bodies.Select(b => (double)b.SurfaceHeight).DefaultIfEmpty(0).Min();
        highestWater = Water.Bodies.Select(b => (double)b.SurfaceHeight).DefaultIfEmpty(0).Max();
        foreach (var tile in world.Tiles)
        {
            token.ThrowIfCancellationRequested();
            if (tile == null) continue;
            foreach (var chunk in tile.Chunks)
            {
                if (chunk == null) continue;
                var key = (chunk.X * WorldChunk.Size / TerrainMeshPatch.Size, chunk.Y * WorldChunk.Size / TerrainMeshPatch.Size);
                var range = ranges.GetValueOrDefault(key, (double.PositiveInfinity, double.NegativeInfinity, false));
                foreach (var cell in chunk.Cells)
                    if (cell.Terrain == TerrainType.Water) range.Item3 = true;
                    else { range.Item1 = Math.Min(range.Item1, cell.Height); range.Item2 = Math.Max(range.Item2, cell.Height); }
                ranges[key] = range;
            }
        }
        int sx = (world.TotalCellWidth - 1) / SurfaceStep + 2, sy = (world.TotalCellHeight - 1) / SurfaceStep + 2;
        surface = new float[sx, sy]; wetNodes = new bool[sx, sy]; pigments = new uint[sx, sy];
        // Recover a continuous display surface from metre-rounded snapshots. This temporary
        // lattice suppresses quantization noise; stored heights and construction flags are untouched.
        Parallel.For(0, sx, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token }, x =>
        {
            for (int y = 0; y < sy; y++)
            {
                int px = x * SurfaceStep, py = y * SurfaceStep; bool wet = IsWater(px, py); wetNodes[x, y] = wet;
                double total = SourceHeight(px, py) * 4, weight = 4;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0 || IsWater(px + dx, py + dy) != wet) continue;
                        total += SourceHeight(px + dx, py + dy); weight++;
                    }
                surface[x, y] = (float)(total / weight);
                double red = 0, green = 0, blue = 0, count = 0;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                    {
                        var biome = Cell(px + dx * 8, py + dy * 8).Terrain;
                        if (biome == TerrainType.Water) continue;
                        var color = biome switch
                        {
                            TerrainType.Forest => new TerrainPigment(125, 153, 110),
                            TerrainType.Hills => new TerrainPigment(163, 173, 124),
                            TerrainType.Mountains => new TerrainPigment(159, 158, 140),
                            _ => new TerrainPigment(168, 180, 127)
                        };
                        red += color.R; green += color.G; blue += color.B; count++;
                    }
                if (count == 0) { red = 190; green = 180; blue = 139; count = 1; }
                red /= count; green /= count; blue /= count;
                double shore = 1 - Library.Generation.TerrainGenerator.SmoothStep(2, 18, Water.DistanceToWater(px, py));
                red += (190 - red) * shore; green += (180 - green) * shore; blue += (139 - blue) * shore;
                pigments[x, y] = (uint)((int)red << 16 | (int)green << 8 | (int)blue);
            }
        });
    }
    public (double Min, double Max) Range(int x, int y)
    {
        var range = ranges.GetValueOrDefault((x, y), (0, 0, false));
        double min = range.Min, max = range.Max;
        if (range.Water) { min = Math.Min(min, lowestWater - 100); max = Math.Max(max, highestWater); }
        if (!absoluteWater && Water.Bodies.Count > 0) min = Math.Min(min, lowestWater);
        return double.IsFinite(min) && double.IsFinite(max) ? (min, max) : (0, 0);
    }
    public ChunkCell Cell(double x, double y) => world.GetCell(Math.Clamp((int)x, 0, (int)Width), Math.Clamp((int)y, 0, (int)Height)) ?? new(0, TerrainType.Plains, 0, true);
    public bool IsWater(double x, double y) => Cell(x, y).Terrain == TerrainType.Water;
    public double WaterLevel(double x, double y) => Water.Level(x, y);
    public TerrainPigment MaterialAt(double x, double y)
    {
        x = Math.Clamp(x, 0, Width); y = Math.Clamp(y, 0, Height);
        int nx = (int)x / SurfaceStep, ny = (int)y / SurfaceStep;
        double tx = (x - nx * SurfaceStep) / SurfaceStep, ty = (y - ny * SurfaceStep) / SurfaceStep;
        byte Channel(int shift)
        {
            double Read(int a, int b) => (pigments[a, b] >> shift) & 255;
            return (byte)Math.Round((Read(nx, ny) * (1 - tx) + Read(nx + 1, ny) * tx) * (1 - ty) +
                (Read(nx, ny + 1) * (1 - tx) + Read(nx + 1, ny + 1) * tx) * ty);
        }
        return new(Channel(16), Channel(8), Channel(0));
    }
    public double SourceHeight(double x, double y)
    {
        x = Math.Clamp(x, 0, Width); y = Math.Clamp(y, 0, Height);
        int ix = (int)x, iy = (int)y; double tx = x - ix, ty = y - iy;
        double Read(int px, int py)
        {
            var c = Cell(px, py);
            if (absoluteWater) return c.Height;
            return c.Terrain == TerrainType.Water ? WaterLevel(px, py) - Math.Abs(c.Height) : Water.GradeBank(px, py, c.Height);
        }
        if (tx == 0 && ty == 0) return Read(ix, iy);
        return (Read(ix, iy) * (1 - tx) + Read(ix + 1, iy) * tx) * (1 - ty) + (Read(ix, iy + 1) * (1 - tx) + Read(ix + 1, iy + 1) * tx) * ty;
    }
    public double GroundHeight(double x, double y)
    {
        x = Math.Clamp(x, 0, Width); y = Math.Clamp(y, 0, Height);
        int nx = (int)x / SurfaceStep, ny = (int)y / SurfaceStep;
        if (wetNodes[nx, ny] || wetNodes[nx + 1, ny] || wetNodes[nx, ny + 1] || wetNodes[nx + 1, ny + 1] || IsWater(x, y)) return SourceHeight(x, y);
        double tx = (x - nx * SurfaceStep) / SurfaceStep, ty = (y - ny * SurfaceStep) / SurfaceStep;
        double interpolated = (surface[nx, ny] * (1 - tx) + surface[nx + 1, ny] * tx) * (1 - ty) + (surface[nx, ny + 1] * (1 - tx) + surface[nx + 1, ny + 1] * tx) * ty;
        double source = SourceHeight(x, y);
        return Math.Clamp(interpolated, source - .45, source + .45);
    }
}

public sealed class TerrainMeshPatch
{
    public const int Size = 128;
    internal const int BucketSize = 8;
    internal const int BucketSide = Size / BucketSize;
    public required int X { get; init; }
    public required int Y { get; init; }
    public required IReadOnlyList<TerrainFace> Faces { get; init; }
    public required double MinimumHeight { get; init; }
    public required double MaximumHeight { get; init; }
    public required double MaximumError { get; init; }
    internal List<int>[] Buckets { get; set; } = [];
    private List<int> Near(double x, double y) => Buckets[Math.Clamp((int)(x - X * Size) / BucketSize, 0, BucketSide - 1) * BucketSide + Math.Clamp((int)(y - Y * Size) / BucketSize, 0, BucketSide - 1)];
    public double HeightAt(double x, double y)
    {
        foreach (int index in Near(x, y)) { var face = Faces[index]; if (face.Contains(x, y)) return face.Interpolate(x, y); }
        throw new ArgumentOutOfRangeException(nameof(x), "Точка находится вне участка поверхности.");
    }
}

/// <summary>Quadtree refinement tests source samples. Shared edge vertices stitch leaves and neighbouring patches.</summary>
public static class TerrainMeshBuilder
{
    private readonly record struct Leaf(int X, int Y, int Size);
    /// <summary>Cheap display fallback. Error is not exhaustively measured (NaN); construction still uses source cells.</summary>
    public static TerrainMeshPatch BuildOverview(TerrainHeightField field, int patchX, int patchY)
    {
        int ox = patchX * TerrainMeshPatch.Size, oy = patchY * TerrainMeshPatch.Size;
        var faces = new List<TerrainFace>(); const int step = 32;
        for (int x = ox; x < Math.Min(field.Width, ox + TerrainMeshPatch.Size); x += step)
            for (int y = oy; y < Math.Min(field.Height, oy + TerrainMeshPatch.Size); y += step)
            {
                TerrainPoint Point(int px, int py) { double a = Math.Min(px, field.Width), b = Math.Min(py, field.Height); return new(a, b, field.GroundHeight(a, b)); }
                var a = Point(x, y); var b = Point(x + step, y); var c = Point(x, y + step); var d = Point(x + step, y + step);
                faces.Add(new(a, b, c)); faces.Add(new(b, d, c));
            }
        return Create(field, patchX, patchY, faces, false);
    }
    public static TerrainMeshPatch Build(TerrainHeightField field, int patchX, int patchY, double tolerance = 1, CancellationToken token = default)
    {
        int ox = patchX * TerrainMeshPatch.Size, oy = patchY * TerrainMeshPatch.Size;
        var leaves = new List<Leaf>();
        Subdivide(ox, oy, TerrainMeshPatch.Size);
        var points = new HashSet<(int X, int Y)>();
        foreach (var leaf in leaves)
        { points.Add((leaf.X, leaf.Y)); points.Add((leaf.X + leaf.Size, leaf.Y)); points.Add((leaf.X, leaf.Y + leaf.Size)); points.Add((leaf.X + leaf.Size, leaf.Y + leaf.Size)); }
        // A fixed boundary cadence is independent of interior refinement and of neighbouring heights.
        for (int i = 0; i <= TerrainMeshPatch.Size; i++)
        { points.Add((ox + i, oy)); points.Add((ox + i, oy + TerrainMeshPatch.Size)); points.Add((ox, oy + i)); points.Add((ox + TerrainMeshPatch.Size, oy + i)); }
        var horizontal = points.GroupBy(p => p.Y).ToDictionary(g => g.Key, g => g.Select(p => p.X).Order().ToArray());
        var vertical = points.GroupBy(p => p.X).ToDictionary(g => g.Key, g => g.Select(p => p.Y).Order().ToArray());
        var faces = new List<TerrainFace>();
        foreach (var leaf in leaves)
        {
            var ring = new List<(int X, int Y)>();
            foreach (int x in horizontal[leaf.Y]) if (x >= leaf.X && x < leaf.X + leaf.Size) ring.Add((x, leaf.Y));
            foreach (int y in vertical[leaf.X + leaf.Size]) if (y >= leaf.Y && y < leaf.Y + leaf.Size) ring.Add((leaf.X + leaf.Size, y));
            foreach (int x in horizontal[leaf.Y + leaf.Size].Reverse()) if (x > leaf.X && x <= leaf.X + leaf.Size) ring.Add((x, leaf.Y + leaf.Size));
            foreach (int y in vertical[leaf.X].Reverse()) if (y > leaf.Y && y <= leaf.Y + leaf.Size) ring.Add((leaf.X, y));
            var center = Point(leaf.X + leaf.Size / 2, leaf.Y + leaf.Size / 2);
            for (int i = 0; i < ring.Count; i++)
            {
                var a = Point(ring[i].X, ring[i].Y); var b = Point(ring[(i + 1) % ring.Count].X, ring[(i + 1) % ring.Count].Y);
                if (Math.Abs((a.X - center.X) * (b.Y - center.Y) - (a.Y - center.Y) * (b.X - center.X)) > 1e-8) faces.Add(new(center, a, b));
            }
        }
        return Create(field, patchX, patchY, faces, true);

        TerrainPoint Point(int x, int y) { double px = Math.Min(x, field.Width), py = Math.Min(y, field.Height); return new(px, py, field.GroundHeight(px, py)); }
        void Subdivide(int x, int y, int size)
        {
            token.ThrowIfCancellationRequested();
            if (x >= field.Width || y >= field.Height) return;
            double a = field.GroundHeight(x, y), b = field.GroundHeight(x + size, y), c = field.GroundHeight(x, y + size), d = field.GroundHeight(x + size, y + size);
            bool patchEdge = x == ox || y == oy || x + size == ox + TerrainMeshPatch.Size || y + size == oy + TerrainMeshPatch.Size;
            bool split = size > (patchEdge ? 16 : 32), boundary = false, wet = field.IsWater(x, y);
            for (int dx = 0; dx <= size; dx++)
                for (int dy = 0; dy <= size; dy++)
                {
                    double tx = (double)dx / size, ty = (double)dy / size;
                    double interpolated = (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
                    if (Math.Abs(field.GroundHeight(x + dx, y + dy) - interpolated) > tolerance) split = true;
                    if (field.IsWater(x + dx, y + dy) != wet) boundary = true;
                    if ((split || boundary) && size > 1) goto Refine;
                }
            Refine:
            if ((split || boundary) && size > 1)
            { int half = size / 2; Subdivide(x, y, half); Subdivide(x + half, y, half); Subdivide(x, y + half, half); Subdivide(x + half, y + half, half); }
            else leaves.Add(new(x, y, size));
        }
    }
    private static TerrainMeshPatch Create(TerrainHeightField field, int patchX, int patchY, List<TerrainFace> faces, bool measureError)
    {
        int ox = patchX * TerrainMeshPatch.Size, oy = patchY * TerrainMeshPatch.Size;
        var buckets = Enumerable.Range(0, TerrainMeshPatch.BucketSide * TerrainMeshPatch.BucketSide).Select(_ => new List<int>()).ToArray();
        for (int index = 0; index < faces.Count; index++)
        {
            var face = faces[index];
            int x0 = Math.Clamp((int)(Math.Min(face.A.X, Math.Min(face.B.X, face.C.X)) - ox) / TerrainMeshPatch.BucketSize, 0, TerrainMeshPatch.BucketSide - 1);
            int x1 = Math.Clamp((int)(Math.Max(face.A.X, Math.Max(face.B.X, face.C.X)) - ox) / TerrainMeshPatch.BucketSize, 0, TerrainMeshPatch.BucketSide - 1);
            int y0 = Math.Clamp((int)(Math.Min(face.A.Y, Math.Min(face.B.Y, face.C.Y)) - oy) / TerrainMeshPatch.BucketSize, 0, TerrainMeshPatch.BucketSide - 1);
            int y1 = Math.Clamp((int)(Math.Max(face.A.Y, Math.Max(face.B.Y, face.C.Y)) - oy) / TerrainMeshPatch.BucketSize, 0, TerrainMeshPatch.BucketSide - 1);
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) buckets[x * TerrainMeshPatch.BucketSide + y].Add(index);
        }
        double error = measureError ? 0 : double.NaN;
        if (measureError)
            for (int x = ox; x <= Math.Min(field.Width, ox + TerrainMeshPatch.Size); x++)
                for (int y = oy; y <= Math.Min(field.Height, oy + TerrainMeshPatch.Size); y++)
                {
                    foreach (int index in buckets[Math.Clamp((x - ox) / TerrainMeshPatch.BucketSize, 0, TerrainMeshPatch.BucketSide - 1) * TerrainMeshPatch.BucketSide + Math.Clamp((y - oy) / TerrainMeshPatch.BucketSize, 0, TerrainMeshPatch.BucketSide - 1)])
                    { var face = faces[index]; if (face.Contains(x, y)) { error = Math.Max(error, Math.Abs(face.Interpolate(x, y) - field.SourceHeight(x, y))); break; } }
                }
        return new()
        {
            X = patchX,
            Y = patchY,
            Faces = faces,
            MinimumHeight = faces.Min(f => Math.Min(f.A.Height, Math.Min(f.B.Height, f.C.Height))),
            MaximumHeight = faces.Max(f => Math.Max(f.A.Height, Math.Max(f.B.Height, f.C.Height))),
            MaximumError = error,
            Buckets = buckets
        };

    }
}
