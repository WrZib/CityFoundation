using Library.Models;

namespace Library.Terrain;

/// <summary>Compact, temporary water components and distance fields shared by generation and rendering.</summary>
public sealed class WaterTopology
{
    public const int Step = 4;
    public const double ShoreWidthMeters = 90;
    private readonly World world;
    private readonly int columns, rows;
    private readonly int[] bodies, nearest;
    private readonly byte[] distance, depthDistance;
    public IReadOnlyList<WaterBody> Bodies => records;
    private readonly List<WaterBody> records = new();
    public WaterTopology(World world, CancellationToken token = default)
    {
        this.world = world; columns = (world.TotalCellWidth + Step - 1) / Step; rows = (world.TotalCellHeight + Step - 1) / Step;
        bodies = new int[columns * rows]; Array.Fill(bodies, -1);
        nearest = new int[bodies.Length]; Array.Fill(nearest, -1);
        distance = new byte[bodies.Length]; depthDistance = new byte[bodies.Length]; Array.Fill(distance, byte.MaxValue); Array.Fill(depthDistance, byte.MaxValue);
        // Sampling a block (rather than only its corner) also preserves narrow inlets and small ponds.
        for (int x = 0; x < columns; x++)
        {
            token.ThrowIfCancellationRequested();
            for (int y = 0; y < rows; y++)
            {
                for (int dx = 0; dx < Step; dx++) for (int dy = 0; dy < Step; dy++)
                    {
                        int px = x * Step + dx, py = y * Step + dy;
                        if (world.GetCell(px, py) is { Terrain: TerrainType.Water })
                        { bodies[x * rows + y] = -2; goto Found; }
                    }
                Found:;
            }
        }
        var queue = new Queue<int>();
        for (int i = 0; i < bodies.Length; i++)
        {
            if (bodies[i] != -2) continue;
            token.ThrowIfCancellationRequested(); int id = records.Count; double bank = double.PositiveInfinity;
            var seed = (X: i / rows * Step, Y: i % rows * Step);
            for (int dx = 0; dx < Step; dx++) for (int dy = 0; dy < Step; dy++)
                    if (world.GetCell(seed.X + dx, seed.Y + dy) is { Terrain: TerrainType.Water }) { seed = (seed.X + dx, seed.Y + dy); goto SeedFound; }
                SeedFound:
            queue.Enqueue(i); bodies[i] = id;
            while (queue.TryDequeue(out int at))
            {
                int x = at / rows, y = at % rows;
                for (int direction = 0; direction < 4; direction++)
                {
                    int adjacent = Neighbour(x, y, direction); if (adjacent < 0) continue;
                    if (bodies[adjacent] == -2) { bodies[adjacent] = id; queue.Enqueue(adjacent); }
                    else if (bodies[adjacent] == -1 && world.GetCell(adjacent / rows * Step, adjacent % rows * Step) is { } cell) bank = Math.Min(bank, cell.Height);
                }
            }
            // Lowest outlet avoids flooding an existing low bank. All banks are graded to this datum.
            float level = double.IsFinite(bank) ? (float)Math.Max(0, Math.Floor(bank) - 1) : 0;
            records.Add(new(seed.X, seed.Y, level));
        }
        foreach (var saved in world.WaterBodies)
        {
            int i = Index(saved.SeedX, saved.SeedY), id = bodies[i];
            if (id >= 0) records[id] = records[id] with { SurfaceHeight = saved.SurfaceHeight };
        }
        if (records.Count == 0) return;
        for (int i = 0; i < bodies.Length; i++)
            if (bodies[i] >= 0) { nearest[i] = bodies[i]; distance[i] = 0; queue.Enqueue(i); }
        Spread(distance, true, (int)Math.Ceiling(ShoreWidthMeters / (Step * world.CellSizeMeters)) + 2);
        for (int i = 0; i < bodies.Length; i++) if (bodies[i] < 0) { depthDistance[i] = 0; queue.Enqueue(i); }
        Spread(depthDistance, false, 16);

        void Spread(byte[] distances, bool copyId, int limit)
        {
            while (queue.TryDequeue(out int at))
            {
                if ((at & 4095) == 0) token.ThrowIfCancellationRequested();
                if (distances[at] >= limit) continue;
                for (int direction = 0; direction < 4; direction++)
                {
                    int next = Neighbour(at / rows, at % rows, direction); if (next < 0) continue;
                    if (distances[next] > distances[at] + 1)
                    {
                        distances[next] = (byte)(distances[at] + 1);
                        if (copyId) nearest[next] = nearest[at]; queue.Enqueue(next);
                    }
                }
            }
        }
    }
    private int Neighbour(int x, int y, int direction) => direction switch
    {
        0 when x > 0 => (x - 1) * rows + y,
        1 when x + 1 < columns => (x + 1) * rows + y,
        2 when y > 0 => x * rows + y - 1,
        3 when y + 1 < rows => x * rows + y + 1,
        _ => -1
    };
    private int Index(double x, double y) => Math.Clamp((int)x / Step, 0, columns - 1) * rows + Math.Clamp((int)y / Step, 0, rows - 1);
    public double Level(double x, double y) => nearest[Index(x, y)] is >= 0 and var id ? records[id].SurfaceHeight : 0;
    public double DistanceToWater(double x, double y) => Sample(distance, x, y);
    public double DistanceToLand(double x, double y) => Sample(depthDistance, x, y);
    private double Sample(byte[] values, double x, double y)
    {
        double gx = Math.Clamp(x / Step, 0, columns - 1), gy = Math.Clamp(y / Step, 0, rows - 1);
        int ix = (int)gx, iy = (int)gy, nx = Math.Min(ix + 1, columns - 1), ny = Math.Min(iy + 1, rows - 1);
        double tx = gx - ix, ty = gy - iy;
        return ((values[ix * rows + iy] * (1 - tx) + values[nx * rows + iy] * tx) * (1 - ty) +
            (values[ix * rows + ny] * (1 - tx) + values[nx * rows + ny] * tx) * ty) * Step * world.CellSizeMeters;
    }
    public double GradeBank(double x, double y, double original)
    {
        double d = DistanceToWater(x, y); if (d >= ShoreWidthMeters) return original;
        // A short, nearly level beach prevents metre-packed cells from becoming a vertical lip at the mask boundary.
        double bank = Level(x, y) + .6, t = Math.Clamp((d - 10) / (ShoreWidthMeters - 10), 0, 1); t = t * t * (3 - 2 * t);
        return bank + (original - bank) * t;
    }
}
