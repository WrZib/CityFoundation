using Library.Models;
using Library.Population;

namespace Library.Transport;

public sealed class JourneyService
{
    private readonly RoutePlanner planner = new();

    public Journey Create(World world, Guid? originId, Guid destinationId, MapPosition position, TravelMode mode, double speedKmH = 60)
    {
        var origin = CityBuildingService.Find(world, originId);
        var start = origin?.Entrance ?? new RoadCell((int)Math.Floor(position.X), (int)Math.Floor(position.Y));
        var journey = new Journey { OriginBuildingId = originId, DestinationBuildingId = destinationId, Mode = mode, Route = [start] };
        EnsureRoute(world, journey, speedKmH);
        return journey;
    }

    public bool EnsureRoute(World world, Journey journey, double speedKmH)
    {
        if (journey.IsFinished) return false;
        long revision = world.RoadNetwork.Revision;
        bool changed = journey.NetworkRevision != revision;
        if (!changed && journey.Status == JourneyStatus.Blocked && world.Clock.ElapsedTicks < journey.RetryAtTicks) return false;
        if (!changed && journey.Status != JourneyStatus.Blocked) return true;
        journey.NetworkRevision = revision;
        var destination = CityBuildingService.Find(world, journey.DestinationBuildingId);
        if (destination is null) return Block(world, journey, "Здание назначения удалено.");
        if (journey.Route.Count == 0) return Block(world, journey, "Не задано начало маршрута.");

        bool valid = journey.Route[^1] == destination.Entrance && world.RoadNetwork.Roads.ContainsKey(journey.CurrentCell) &&
            (journey.Mode == TravelMode.Pedestrian || !world.RoadNetwork.IsClosedToVehicles(destination.Entrance));
        for (int i = journey.SegmentIndex; valid && i + 1 < journey.Route.Count; i++)
            valid = world.RoadNetwork.CanTravel(journey.Route[i], journey.Route[i + 1], journey.Mode);
        if (valid)
        {
            journey.Status = JourneyStatus.Moving; journey.Problem = ""; return true;
        }

        var start = journey.CurrentCell;
        bool partial = journey.SegmentProgressMeters > .000001;
        if (partial)
        {
            if (journey.SegmentIndex + 1 >= journey.Route.Count ||
                !world.RoadNetwork.CanTravel(start, journey.Route[journey.SegmentIndex + 1], journey.Mode))
                return Block(world, journey, "Дорога под участником движения повреждена. Ожидание восстановления.");
            start = journey.Route[journey.SegmentIndex + 1];
        }
        var result = planner.Find(world, start, destination.Entrance, journey.Mode, speedKmH);
        if (result.Cells.Count == 0) return Block(world, journey, "Нет доступного маршрута.");
        var current = journey.CurrentCell;
        journey.Route = partial ? new[] { current }.Concat(result.Cells).ToList() : result.Cells.ToList();
        journey.SegmentIndex = 0;
        if (!partial) journey.SegmentProgressMeters = 0;
        journey.Status = JourneyStatus.Moving; journey.Problem = "";
        return true;
    }

    public MapPosition Advance(World world, Journey journey, MapPosition position, TimeSpan elapsed,
        double speedKmH = 60, Func<RoadCell, RoadCell, bool>? canEnter = null,
        Func<MapPosition, double>? speedMultiplier = null)
    {
        if (journey.IsFinished) return position;
        journey.TravelSeconds += elapsed.TotalSeconds;
        if (!EnsureRoute(world, journey, speedKmH)) return position;
        double seconds = elapsed.TotalSeconds / MovementTiming.GameSecondsPerMovementSecond;
        double cellMeters = world.CellSizeMeters * ConstructionGrid.CellSize;
        while (journey.SegmentIndex + 1 < journey.Route.Count && seconds > .0000001)
        {
            var from = journey.Route[journey.SegmentIndex]; var to = journey.Route[journey.SegmentIndex + 1];
            if (canEnter != null && !canEnter(from, to))
            { journey.Status = JourneyStatus.WaitingForTraffic; journey.Problem = "Впереди занят участок дороги."; return position; }
            double speed = RoutePlanner.EdgeSpeed(world, from, to, journey.Mode, speedKmH);
            if (speedMultiplier != null) speed *= speedMultiplier(position);
            double distance = Math.Min(cellMeters - journey.SegmentProgressMeters, seconds * speed);
            journey.SegmentProgressMeters += distance; journey.DistanceTravelledMeters += distance;
            journey.HasDeparted = true;
            seconds -= distance / speed;
            double fraction = journey.SegmentProgressMeters / cellMeters;
            position = new(from.X + .5 + (to.X - from.X) * fraction, from.Y + .5 + (to.Y - from.Y) * fraction);
            if (journey.SegmentProgressMeters + .0000001 >= cellMeters)
            { journey.SegmentIndex++; journey.SegmentProgressMeters = 0; }
        }
        journey.Status = journey.SegmentIndex + 1 >= journey.Route.Count ? JourneyStatus.Arrived : JourneyStatus.Moving;
        journey.Problem = "";
        if (journey.IsFinished) { journey.HasDeparted = true; position = MapPosition.Center(journey.Route[^1]); }
        return position;
    }

    public static void Retarget(Journey journey, Guid destinationId)
    { journey.DestinationBuildingId = destinationId; journey.NetworkRevision = -1; }

    private static bool Block(World world, Journey journey, string reason)
    {
        journey.Status = JourneyStatus.Blocked; journey.Problem = reason;
        journey.RetryAtTicks = world.Clock.ElapsedTicks + TimeSpan.TicksPerMinute;
        return false;
    }
}
