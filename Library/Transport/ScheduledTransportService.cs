using System.Text.Json.Serialization;
using Library.Construction;
using Library.Models;
using Library.Population;
using Library.Terrain;

namespace Library.Transport;

public enum ScheduledTransportMode { Air, Sea }
public enum ScheduledTransportStatus { Scheduled, InTransit, Arrived, Cancelled }

public sealed class ScheduledTransportTrip
{
    public Guid Id { get; set; }
    public ScheduledTransportMode Mode { get; set; }
    public Guid OriginTerminalId { get; set; }
    public Guid DestinationTerminalId { get; set; }
    public DateTime DepartureAt { get; set; }
    public DateTime ArrivalAt { get; set; }
    public ScheduledTransportStatus Status { get; set; }
    public List<Guid> PassengerIds { get; set; } = new();
    public List<MapPosition> Route { get; set; } = new();
    public MapPosition Position { get; set; }
}

public sealed class ScheduledTransportState
{
    public List<ScheduledTransportTrip> Trips { get; set; } = new();
    [JsonIgnore] public long Revision { get; private set; }
    public void Touch() => Revision++;
}

public static class ScheduledTransportService
{
    public const int PlaneCapacity = 120;
    public const int ShipCapacity = 500;
    public static bool IsTerminal(BuildingKind kind) => kind is BuildingKind.Airport or BuildingKind.Seaport;
    public static BuildingKind TerminalKind(ScheduledTransportMode mode) => mode == ScheduledTransportMode.Air ? BuildingKind.Airport : BuildingKind.Seaport;
    public static ScheduledTransportMode ModeFor(BuildingKind kind) => kind switch
    {
        BuildingKind.Airport => ScheduledTransportMode.Air,
        BuildingKind.Seaport => ScheduledTransportMode.Sea,
        _ => throw new InvalidOperationException("Выберите аэропорт или морской порт.")
    };

    public static ScheduledTransportTrip SchedulePassenger(World world, Guid residentId, Guid originId, Guid destinationId, DateTime departureAt)
    {
        var city = world.City;
        var person = city.Residents.FirstOrDefault(r => r.Id == residentId && r.IsAlive)
            ?? throw new InvalidOperationException("Выберите живого жителя.");
        var origin = city.Buildings.FirstOrDefault(b => b.Id == originId)
            ?? throw new InvalidOperationException("Терминал отправления уже снесён.");
        var destination = city.Buildings.FirstOrDefault(b => b.Id == destinationId)
            ?? throw new InvalidOperationException("Терминал назначения уже снесён.");
        var mode = ModeFor(origin.Kind);
        if (destination.Id == origin.Id || destination.Kind != origin.Kind)
            throw new InvalidOperationException(mode == ScheduledTransportMode.Air
                ? "Для полёта выберите другой аэропорт."
                : "Для морского рейса выберите другой морской порт.");
        if (city.Buildings.Count(b => b.Kind == origin.Kind) < 2)
            throw new InvalidOperationException(mode == ScheduledTransportMode.Air
                ? "Для полёта постройте как минимум два аэропорта."
                : "Для морского рейса постройте как минимум два морских порта.");
        if (departureAt <= world.Clock.Now || departureAt < Simulation.GameClock.Epoch)
            throw new InvalidOperationException("Выберите дату и время позже текущего игрового времени.");
        var route = BuildRoute(world, origin, destination, mode);
        if (person.CurrentScheduledTripId != null || person.CurrentBusBookingId != null || city.BusBookings.Any(b => b.ResidentId == residentId &&
            b.Status is BusBookingStatus.Scheduled or BusBookingStatus.WalkingToStop or BusBookingStatus.WaitingAtStop or BusBookingStatus.Onboard) || city.ScheduledTransport.Trips.Any(t =>
            t.PassengerIds.Contains(residentId) && t.Status == ScheduledTransportStatus.Scheduled))
            throw new InvalidOperationException("У жителя уже назначен транспортный рейс.");

        var trip = city.ScheduledTransport.Trips.FirstOrDefault(t => t.Mode == mode && t.Status == ScheduledTransportStatus.Scheduled &&
            t.OriginTerminalId == originId && t.DestinationTerminalId == destinationId && t.DepartureAt == departureAt);
        int capacity = mode == ScheduledTransportMode.Air ? PlaneCapacity : ShipCapacity;
        if (trip != null && trip.PassengerIds.Count >= capacity)
            throw new InvalidOperationException($"На рейсе больше нет мест (вместимость: {capacity}).");
        if (trip == null)
        {
            var duration = EstimateDuration(world, route, mode);
            trip = new ScheduledTransportTrip
            {
                Id = city.NewId(), Mode = mode, OriginTerminalId = originId, DestinationTerminalId = destinationId,
                DepartureAt = departureAt, ArrivalAt = departureAt.Add(duration), Status = ScheduledTransportStatus.Scheduled,
                Position = MapPosition.Center(origin.Cell), Route = route
            };
            city.ScheduledTransport.Trips.Add(trip);
        }
        trip.PassengerIds.Add(residentId);
        city.ScheduledTransport.Touch();
        city.Revision++;
        city.Log(world.Clock.Now, $"{person.Name}: назначен {(mode == ScheduledTransportMode.Air ? "авиарейс" : "морской рейс")} {origin.Name} → {destination.Name}, {departureAt:dd.MM.yyyy HH:mm}.");
        return trip;
    }

    public static IReadOnlyList<ScheduledTransportTrip> ForTerminal(World world, Guid terminalId) =>
        world.City.ScheduledTransport.Trips.Where(t => t.OriginTerminalId == terminalId || t.DestinationTerminalId == terminalId)
            .OrderBy(t => t.DepartureAt).ToArray();

    public static bool HasWaterAccess(World world, RoadCell terminalCell) => WaterAccessCells(world, terminalCell).Count > 0;

    private static List<MapPosition> BuildRoute(World world, CityBuilding origin, CityBuilding destination, ScheduledTransportMode mode)
    {
        if (mode == ScheduledTransportMode.Air) return [MapPosition.Center(origin.Cell), MapPosition.Center(destination.Cell)];
        var starts = WaterAccessCells(world, origin.Cell);
        var targets = WaterAccessCells(world, destination.Cell).ToHashSet();
        if (starts.Count == 0 || targets.Count == 0)
            throw new InvalidOperationException("Морской порт должен выходить к воде. Постройте порты рядом с берегом.");
        var queue = new Queue<RoadCell>();
        var previous = new Dictionary<RoadCell, RoadCell?>();
        foreach (var start in starts) { queue.Enqueue(start); previous[start] = null; }
        RoadCell? found = null;
        while (queue.TryDequeue(out var current))
        {
            if (targets.Contains(current)) { found = current; break; }
            foreach (var next in Neighbors(current))
                if (!previous.ContainsKey(next) && IsNavigableWaterCell(world, next)) { previous[next] = current; queue.Enqueue(next); }
        }
        if (found is null) throw new InvalidOperationException("Между портами нет непрерывного водного пути.");
        var waterPath = new List<RoadCell>();
        for (RoadCell? at = found; at is { } cell; at = previous[cell]) waterPath.Add(cell);
        waterPath.Reverse();
        return new[] { MapPosition.Center(origin.Cell) }.Concat(waterPath.Select(MapPosition.Center))
            .Append(MapPosition.Center(destination.Cell)).ToList();
    }

    private static List<RoadCell> WaterAccessCells(World world, RoadCell terminal)
    {
        var maxX = world.TotalCellWidth / ConstructionGrid.CellSize;
        var maxY = world.TotalCellHeight / ConstructionGrid.CellSize;
        return Neighbors(terminal).Where(c => c.X >= 0 && c.Y >= 0 && c.X < maxX && c.Y < maxY && SharesWaterBorder(world, terminal, c)).ToList();
    }

    private static bool SharesWaterBorder(World world, RoadCell terminal, RoadCell neighbor)
    {
        int firstX = terminal.X * ConstructionGrid.CellSize, firstY = terminal.Y * ConstructionGrid.CellSize;
        for (int offset = 0; offset < ConstructionGrid.CellSize; offset++)
        {
            int x = neighbor.X < terminal.X ? firstX - 1 : neighbor.X > terminal.X ? firstX + ConstructionGrid.CellSize : firstX + offset;
            int y = neighbor.Y < terminal.Y ? firstY - 1 : neighbor.Y > terminal.Y ? firstY + ConstructionGrid.CellSize : firstY + offset;
            if (world.GetCell(x, y)?.Terrain == TerrainType.Water) return true;
        }
        return false;
    }

    private static bool IsNavigableWaterCell(World world, RoadCell cell) =>
        WaterCellCount(world, cell) >= ConstructionGrid.CellSize;

    private static int WaterCellCount(World world, RoadCell cell)
    {
        int count = 0;
        for (int x = 0; x < ConstructionGrid.CellSize; x++)
        for (int y = 0; y < ConstructionGrid.CellSize; y++)
            if (world.GetCell(cell.X * ConstructionGrid.CellSize + x, cell.Y * ConstructionGrid.CellSize + y)?.Terrain == TerrainType.Water) count++;
        return count;
    }

    private static IEnumerable<RoadCell> Neighbors(RoadCell cell)
    {
        yield return new(cell.X - 1, cell.Y); yield return new(cell.X + 1, cell.Y);
        yield return new(cell.X, cell.Y - 1); yield return new(cell.X, cell.Y + 1);
    }

    public static void CancelForRemovedTerminal(World world, Guid terminalId)
    {
        foreach (var trip in world.City.ScheduledTransport.Trips.Where(t =>
            (t.OriginTerminalId == terminalId || t.DestinationTerminalId == terminalId) &&
            t.Status is ScheduledTransportStatus.Scheduled or ScheduledTransportStatus.InTransit))
            Cancel(world, trip, "терминал снесён", terminalId);
    }

    internal static void Cancel(World world, ScheduledTransportTrip trip, string reason, Guid? unavailableTerminalId = null)
    {
        trip.Status = ScheduledTransportStatus.Cancelled;
        var fallback = new[] { trip.OriginTerminalId, trip.DestinationTerminalId }
            .Where(id => id != unavailableTerminalId).Select(id => world.City.Buildings.FirstOrDefault(b => b.Id == id)).FirstOrDefault(b => b != null);
        foreach (var id in trip.PassengerIds)
        {
            var person = world.City.Residents.FirstOrDefault(r => r.Id == id);
            if (person is null || person.CurrentScheduledTripId != trip.Id) continue;
            person.CurrentScheduledTripId = null;
            var home = fallback ?? world.City.Buildings.FirstOrDefault(b => b.Id == world.City.Households.FirstOrDefault(h => h.Id == person.HouseholdId)?.HomeId);
            person.CurrentBuildingId = home?.Id;
            if (home != null) person.Position = MapPosition.Center(home.Cell);
            person.Journey = null;
            person.Activity = person.IsAlive ? ResidentActivity.AtHome : ResidentActivity.Deceased;
            person.Problem = "Рейс отменён: " + reason + ".";
        }
        world.City.ScheduledTransport.Touch();
        world.City.Revision++;
        world.City.Log(world.Clock.Now, $"Рейс {trip.Id:N} отменён: {reason}.");
    }

    private static TimeSpan EstimateDuration(World world, IReadOnlyList<MapPosition> route, ScheduledTransportMode mode)
    {
        double cellDistance = 0;
        for (int i = 0; i + 1 < route.Count; i++)
            cellDistance += Math.Sqrt(Math.Pow(route[i + 1].X - route[i].X, 2) + Math.Pow(route[i + 1].Y - route[i].Y, 2));
        double kilometers = cellDistance * world.CellSizeMeters * ConstructionGrid.CellSize / 1000;
        double hours = kilometers / (mode == ScheduledTransportMode.Air ? 700 : 35);
        return TimeSpan.FromMinutes(Math.Max(mode == ScheduledTransportMode.Air ? 20 : 60, hours * 60));
    }
}
