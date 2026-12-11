using Library.Models;

namespace Library.Transport;

/// <summary>A* minimizes travel time, using physical length and the speeds of both connected road cells.</summary>
public sealed class RoutePlanner
{
    public static double RoadSpeedMetersPerSecond(RoadType type) => type switch
    {
        RoadType.Dirt => 25 / 3.6,
        RoadType.Ordinary => 50 / 3.6,
        RoadType.Highway => 90 / 3.6,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    public static double EdgeSpeed(World world, RoadCell from, RoadCell to, TravelMode mode, double maximumSpeedKmH)
    {
        if (mode == TravelMode.Pedestrian) return 1.4;
        return Math.Min(maximumSpeedKmH / 3.6, Math.Min(RoadSpeedMetersPerSecond(world.RoadNetwork.Roads[from].Type),
            RoadSpeedMetersPerSecond(world.RoadNetwork.Roads[to].Type)));
    }

    public RouteResult Find(World world, RoadCell start, RoadCell end, TravelMode mode = TravelMode.Vehicle, double maximumSpeedKmH = 90)
    {
        if (!double.IsFinite(maximumSpeedKmH) || maximumSpeedKmH <= 0) throw new ArgumentOutOfRangeException(nameof(maximumSpeedKmH));
        var network = world.RoadNetwork;
        if (!network.Roads.ContainsKey(start) || !network.Roads.ContainsKey(end) ||
            mode != TravelMode.Pedestrian && network.IsClosedToVehicles(end)) return new([], 0, 0);
        double cellMeters = world.CellSizeMeters * ConstructionGrid.CellSize;
        var frontier = new PriorityQueue<RoadCell, double>();
        var costs = new Dictionary<RoadCell, double> { [start] = 0 };
        var previous = new Dictionary<RoadCell, RoadCell>();
        frontier.Enqueue(start, 0);
        double maximumMetersPerSecond = mode == TravelMode.Pedestrian ? 1.4 : Math.Min(maximumSpeedKmH / 3.6, 90 / 3.6);
        while (frontier.TryDequeue(out var current, out _))
        {
            if (current == end) break;
            foreach (var next in network.GetNeighbours(current, mode))
            {
                double cost = costs[current] + cellMeters / EdgeSpeed(world, current, next, mode, maximumSpeedKmH);
                if (costs.TryGetValue(next, out double old) && cost >= old) continue;
                costs[next] = cost; previous[next] = current;
                double heuristic = (Math.Abs(next.X - end.X) + Math.Abs(next.Y - end.Y)) * cellMeters / maximumMetersPerSecond;
                frontier.Enqueue(next, cost + heuristic);
            }
        }
        if (!costs.TryGetValue(end, out double seconds)) return new([], 0, 0);
        var path = new List<RoadCell> { end };
        for (var at = end; at != start;) { at = previous[at]; path.Add(at); }
        path.Reverse();
        return new(path, (path.Count - 1) * cellMeters, seconds * MovementTiming.GameSecondsPerMovementSecond);
    }
}
