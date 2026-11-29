using Library.Models;
using Library.Terrain;

namespace Library.Generation;

public static class ShorelineGenerator
{
    public static void Apply(World world, TerrainSurface original)
    {
        var topology = new WaterTopology(world);
        if (topology.Bodies.Count == 0) return;
        Parallel.ForEach(world.Tiles.Cast<WorldTile>().SelectMany(tile => tile.Chunks.Cast<WorldChunk>()),
            new ParallelOptions { MaxDegreeOfParallelism = 4 }, chunk =>
            {
                for (int x = 0; x < WorldChunk.Size; x++) for (int y = 0; y < WorldChunk.Size; y++)
                    {
                        int px = chunk.X * WorldChunk.Size + x, py = chunk.Y * WorldChunk.Size + y;
                        var cell = chunk.Cells[x, y];
                        if (cell.Terrain == TerrainType.Water)
                        {
                            double t = Math.Clamp(topology.DistanceToLand(px, py) / 40, 0, 1); t = t * t * (3 - 2 * t);
                            cell.Height = (float)(topology.Level(px, py) - Math.Max(1, Math.Abs(cell.Height) * t));
                        }
                        else if (topology.DistanceToWater(px, py) < WaterTopology.ShoreWidthMeters)
                        {
                            double Height(int a, int b) => topology.GradeBank(a, b, original.Sample(a, b).HeightMeters);
                            double h = Height(px, py);
                            int left = Math.Max(0, px - 1), right = Math.Min(world.TotalCellWidth - 1, px + 1);
                            int up = Math.Max(0, py - 1), down = Math.Min(world.TotalCellHeight - 1, py + 1);
                            double dx = (Height(right, py) - Height(left, py)) / ((right - left) * world.CellSizeMeters);
                            double dy = (Height(px, down) - Height(px, up)) / ((down - up) * world.CellSizeMeters);
                            cell.Height = (float)h; cell.Slope = (float)(Math.Atan(Math.Sqrt(dx * dx + dy * dy)) * 180 / Math.PI);
                            cell.IsBuildable = cell.Terrain != TerrainType.Mountains && cell.Slope <= 8;
                        }
                        chunk.Cells[x, y] = cell;
                    }
            });
        world.WaterBodies = topology.Bodies.ToList();
    }
}
