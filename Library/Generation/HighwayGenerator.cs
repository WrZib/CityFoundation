using Library.Construction;
using Library.Models;

namespace Library.Generation;

/// <summary>A continuous dry-land spine with branches from one junction; never disconnected fragments.</summary>
public sealed class HighwayGenerator
{
    public void Generate(World world, int seed)
    {
        if (world.Roads.Count != 0) throw new InvalidOperationException("Магистрали создаются только в новом мире.");
        var construction = new RoadConstructionService(world);
        int columns = world.TotalCellWidth / ConstructionGrid.CellSize;
        int rows = world.TotalCellHeight / ConstructionGrid.CellSize;
        var random = new Random(seed ^ 0x4D4150);
        int preferredRow = random.Next(rows);
        (int X, int Y, int Length) best = (0, 0, 0);
        for (int y = 0; y < rows; y++)
        {
            int start = 0;
            for (int x = 0; x <= columns; x++)
            {
                if (x < columns && construction.IsBuildable(new(x, y))) continue;
                int length = x - start;
                if (length > best.Length || length == best.Length &&
                    Math.Abs(y - preferredRow) < Math.Abs(best.Y - preferredRow)) best = (start, y, length);
                start = x + 1;
            }
        }
        if (best.Length == 0) return; // No artificial bridges or roads over mountains.
        for (int x = best.X; x < best.X + best.Length; x++)
            world.Roads.Add(new(new(x, best.Y), RoadType.Highway, RoadDirection.TwoWay, RoadAxis.Horizontal));
        int junctionX = best.X + best.Length / 2;
        bool hasBranch = false;
        foreach (int sign in new[] { -1, 1 })
        for (int y = best.Y + sign; y >= 0 && y < rows; y += sign)
        {
            if (!construction.IsBuildable(new(junctionX, y))) break;
            world.Roads.Add(new(new(junctionX, y), RoadType.Highway, RoadDirection.TwoWay, RoadAxis.Vertical));
            hasBranch = true;
        }
        if (hasBranch) world.Roads.Single(r => r.Cell == new RoadCell(junctionX, best.Y)).Axis = RoadAxis.Cross;
        world.RebuildRoadNetwork();
    }
}
