using Library.Models;
using Library.Population;

namespace Library.Incidents;

public sealed class IncidentState
{
    public RandomIncidentSettings RandomEvents { get; set; } = new();
    public List<Tornado> Tornadoes { get; set; } = new();
    public List<FallenTree> FallenTrees { get; set; } = new();
    public List<VehicleBreakdown> Breakdowns { get; set; } = new();
    public List<DumpSite> Dumps { get; set; } = new();
    public HashSet<RoadCell> BareGround { get; set; } = new();
    public HashSet<RoadCell> GeneratedTreeFallCells { get; set; } = new();
    public HashSet<RoadCell> RestoredGeneratedTrees { get; set; } = new();
    public HashSet<RoadCell> RemovedGeneratedTrees { get; set; } = new();
    public Dictionary<Guid, double> TornadoWear { get; set; } = new();
    [System.Text.Json.Serialization.JsonIgnore] public long TreeFallRevision { get; internal set; }
    [System.Text.Json.Serialization.JsonIgnore] public long GroundRevision { get; internal set; }

    // Определяет направление сгенерированного дерева по координатам и зерну карты, чтобы оно сохранялось при загрузке.
    public int? GeneratedTreeFallDirection(int x, int y, int seed) =>
        GeneratedTreeFallCells.Contains(new(x / ConstructionGrid.CellSize, y / ConstructionGrid.CellSize)) &&
            !RestoredGeneratedTrees.Contains(new(x, y)) && !RemovedGeneratedTrees.Contains(new(x, y))
            ? unchecked((int)((uint)(x * 374761393 ^ y * 668265263 ^ seed) >> 17) & 7)
            : null;

    // Проверяет, есть ли у машины действующая поломка.
    public bool IsBroken(Guid vehicleId)
    {
        foreach (var item in Breakdowns)
            if (item.VehicleId == vehicleId) return true;
        return false;
    }

    // Проверяет, попадает ли клетка в зону влияния хотя бы одной свалки.
    public bool HasOdor(RoadCell cell)
    {
        foreach (var dump in Dumps)
            if (dump.Affects(cell)) return true;
        return false;
    }

    // Проверяет состояние инцидентов при загрузке, чтобы ссылки, координаты и параметры оставались согласованными.
    internal static void Validate(World world)
    {
        var state = world.City.Incidents;
        if (state?.Tornadoes == null || state.FallenTrees == null || state.Breakdowns == null ||
            state.Dumps == null || state.BareGround == null || state.GeneratedTreeFallCells == null ||
            state.RestoredGeneratedTrees == null || state.RemovedGeneratedTrees == null || state.TornadoWear == null)
            throw new InvalidDataException("Отсутствуют данные инцидентов.");

        var ids = new HashSet<Guid>();
        var roadCells = new HashSet<RoadCell>();
        var dumpCells = new HashSet<RoadCell>();
        var brokenVehicles = new HashSet<Guid>();
        var vehicles = world.City.Vehicles.Select(vehicle => vehicle.Id).ToHashSet();
        if (state.RandomEvents == null || !state.RandomEvents.IsValid(world.Clock.ElapsedTicks / TimeSpan.TicksPerDay) ||
            state.BareGround.Any(cell => !Inside(cell)) || state.GeneratedTreeFallCells.Any(cell => !Inside(cell)) ||
            state.RestoredGeneratedTrees.Overlaps(state.RemovedGeneratedTrees) ||
            state.RemovedGeneratedTrees.Any(point => !InsideTerrain(point)) ||
            state.RestoredGeneratedTrees.Any(point => !InsideTerrain(point) ||
                !state.GeneratedTreeFallCells.Contains(new(point.X / ConstructionGrid.CellSize, point.Y / ConstructionGrid.CellSize))) ||
            state.TornadoWear.Any(entry => entry.Key == Guid.Empty || !double.IsFinite(entry.Value) || entry.Value is <= 0 or > 100) ||
            state.Tornadoes.Any(item => item == null || !AddId(item.Id) || !ValidTornado(item)) ||
            state.FallenTrees.Any(item => item == null || !AddId(item.Id) || !roadCells.Add(item.Road) ||
                !Inside(item.Road) || !Inside(item.Source) || !RoadNetwork.AdjacentCells(item.Source).Contains(item.Road) ||
                item.Type is { } type && !Enum.IsDefined(type) ||
                item.OriginalTreeId == Guid.Empty || !ValidDate(item.StartedAt)) ||
            state.Breakdowns.Any(item => item == null || !AddId(item.Id) || !brokenVehicles.Add(item.VehicleId) ||
                !vehicles.Contains(item.VehicleId) || !ValidDate(item.StartedAt)) ||
            state.Dumps.Any(item => item == null || !AddId(item.Id) || !dumpCells.Add(item.Cell) ||
                !Inside(item.Cell) || item.Radius is < 1 or > IncidentService.MaxDumpRadius || !ValidDate(item.StartedAt)))
            throw new InvalidDataException("Сохранение содержит некорректные данные инцидентов.");

        // Отсеивает пустые и повторяющиеся идентификаторы инцидентов.
        bool AddId(Guid id) => id != Guid.Empty && ids.Add(id);
        // Проверяет координаты клетки в строительной сетке.
        bool Inside(RoadCell cell) => IncidentService.Inside(world, cell);
        // Проверяет координаты отдельного дерева в более мелкой сетке рельефа.
        bool InsideTerrain(RoadCell point) => (uint)point.X < world.TotalCellWidth && (uint)point.Y < world.TotalCellHeight;
        // Проверяет, что сохранённое время события укладывается в игровой календарь.
        bool ValidDate(DateTime? date) => date is null || date >= Simulation.GameClock.Epoch && date <= world.Clock.Now;
        // Проверяет маршрут, текущее положение и параметры сохранённого торнадо.
        bool ValidTornado(Tornado item) =>
            item.Route != null && item.Route.Count is >= 2 and <= IncidentService.MaxRoutePoints && item.Route.All(Inside) &&
            item.NextPoint >= 1 && item.NextPoint < item.Route.Count && item.DamagedBuildings != null && ValidDate(item.StartedAt) &&
            item.Diameter is >= 1 and <= IncidentService.MaxDiameter &&
            item.SpeedKmH is >= IncidentService.MinSpeedKmH and <= IncidentService.MaxSpeedKmH &&
            item.Position.X >= 0 && item.Position.Y >= 0 &&
            item.Position.X < world.TotalCellWidth / ConstructionGrid.CellSize &&
            item.Position.Y < world.TotalCellHeight / ConstructionGrid.CellSize;
    }
}

public sealed class Tornado
{
    public Guid Id { get; set; }
    public DateTime? StartedAt { get; set; }
    public List<RoadCell> Route { get; set; } = new();
    public int Diameter { get; set; }
    public double SpeedKmH { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public double WearDamage => Math.Clamp(15 * (Diameter / 5.0) * (SpeedKmH / 45.0), 1, 100);
    public MapPosition Position { get; set; }
    public int NextPoint { get; set; } = 1;
    public HashSet<Guid> DamagedBuildings { get; set; } = new();
}

public sealed record FallenTree(Guid Id, RoadCell Source, RoadCell Road, TreeModelType? Type = null,
    DateTime? StartedAt = null, Guid? OriginalTreeId = null, string? OriginalTreeName = null);
public sealed record VehicleBreakdown(Guid Id, Guid VehicleId, DateTime? StartedAt = null);
public sealed record DumpSite(Guid Id, RoadCell Cell, int Radius, DateTime? StartedAt = null)
{
    // Определяет, находится ли клетка в пределах радиуса этой свалки.
    public bool Affects(RoadCell cell)
    {
        long dx = (long)cell.X - Cell.X, dy = (long)cell.Y - Cell.Y;
        return Math.Abs(dx) <= Radius && Math.Abs(dy) <= Radius && dx * dx + dy * dy <= Radius * Radius;
    }
}
