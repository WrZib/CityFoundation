namespace Library.Models;

public enum TravelMode { Vehicle, Pedestrian, Bus }

/// <summary>The same physical connections are used by routing and rendering.</summary>
public sealed class RoadNetwork
{
    private readonly Dictionary<RoadCell, Road> roads = new();
    private readonly HashSet<RoadCell> vehicleClosures = new();

    public IReadOnlyDictionary<RoadCell, Road> Roads => roads;
    public long Revision { get; private set; }

    public void Rebuild(IEnumerable<Road> source, IEnumerable<RoadCell>? closedCells = null)
    {
        roads.Clear();
        foreach (var road in source)
            if (!roads.TryAdd(road.Cell, road))
                throw new ArgumentException("Две дороги занимают одну клетку.", nameof(source));
        if (closedCells != null)
        {
            vehicleClosures.Clear();
            vehicleClosures.UnionWith(closedCells);
        }
        Revision++;
    }

    public bool IsClosedToVehicles(RoadCell cell) => vehicleClosures.Contains(cell);

    internal void SetVehicleClosure(RoadCell cell, bool closed)
    {
        if (closed ? vehicleClosures.Add(cell) : vehicleClosures.Remove(cell)) Revision++;
    }

    public static IEnumerable<RoadCell> AdjacentCells(RoadCell cell)
    {
        yield return new(cell.X - 1, cell.Y);
        yield return new(cell.X + 1, cell.Y);
        yield return new(cell.X, cell.Y - 1);
        yield return new(cell.X, cell.Y + 1);
    }

    public bool IsConnected(RoadCell from, RoadCell to)
    {
        if (!roads.TryGetValue(from, out var a) || !roads.TryGetValue(to, out var b)) return false;
        int dx = to.X - from.X, dy = to.Y - from.Y;
        if (Math.Abs(dx) + Math.Abs(dy) != 1) return false;
        return SupportsAxis(a, dx != 0) && SupportsAxis(b, dx != 0);
    }

    private static bool SupportsAxis(Road road, bool horizontal) => road.Axis == RoadAxis.Cross ||
        road.Axis == (horizontal ? RoadAxis.Horizontal : RoadAxis.Vertical);

    public bool CanTravel(RoadCell from, RoadCell to, TravelMode mode = TravelMode.Vehicle)
    {
        if (!IsConnected(from, to)) return false;
        if (mode == TravelMode.Pedestrian) return true;
        // A vehicle already on the closed cell can leave it, but others cannot enter.
        return !IsClosedToVehicles(to) && AllowsDirection(roads[from], from, to) && AllowsDirection(roads[to], from, to);
    }

    private static bool AllowsDirection(Road road, RoadCell from, RoadCell to)
    {
        if (road.Direction == RoadDirection.TwoWay) return true;
        if (road.OneWayFrom is not { } previous) return false;
        int dx = road.Cell.X - previous.X, dy = road.Cell.Y - previous.Y;
        return Math.Abs(dx) + Math.Abs(dy) == 1 && to.X - from.X == dx && to.Y - from.Y == dy;
    }

    public IEnumerable<RoadCell> GetNeighbours(RoadCell cell, TravelMode mode = TravelMode.Vehicle) =>
        AdjacentCells(cell).Where(next => CanTravel(cell, next, mode));

    /// <summary>Shortest route by cell count; missing or unreachable endpoints give an empty route.</summary>
    public IReadOnlyList<RoadCell> FindShortestRoute(RoadCell start, RoadCell end, TravelMode mode = TravelMode.Vehicle)
    {
        if (!roads.ContainsKey(start) || !roads.ContainsKey(end) || mode != TravelMode.Pedestrian && IsClosedToVehicles(end))
            return Array.Empty<RoadCell>();
        var queue = new Queue<RoadCell>();
        var previous = new Dictionary<RoadCell, RoadCell?> { [start] = null };
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == end) break;
            foreach (var next in GetNeighbours(current, mode))
                if (!previous.ContainsKey(next)) { previous[next] = current; queue.Enqueue(next); }
        }
        if (!previous.ContainsKey(end)) return Array.Empty<RoadCell>();
        var result = new List<RoadCell>();
        for (RoadCell? at = end; at is not null; at = previous[at.Value]) result.Add(at.Value);
        result.Reverse();
        return result;
    }
}
