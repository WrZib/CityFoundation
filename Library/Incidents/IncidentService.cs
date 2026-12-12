using Library.Models;
using Library.Population;
using Library.Transport;

namespace Library.Incidents;

public static class IncidentService
{
    public const int MaxRoutePoints = 1024;
    public const int MaxDiameter = 24;
    public const int MaxDumpRadius = 30;
    public const int MinSpeedKmH = 10;
    public const int MaxSpeedKmH = 150;
    public const int BreakdownRadius = 2;
    public const int BreakdownSlowdown = 3;

    // Проверяет параметры и маршрут, а затем добавляет торнадо в симуляцию.
    public static Tornado StartTornado(World world, IReadOnlyList<RoadCell> route, int diameter, double speedKmH)
    {
        if (route.Count is < 2 or > MaxRoutePoints || route.Any(cell => !Inside(world, cell)) ||
            route.Zip(route.Skip(1)).Any(pair => pair.First == pair.Second))
            throw new InvalidOperationException("Нарисуйте маршрут из нескольких клеток внутри карты.");
        if (diameter is < 1 or > MaxDiameter || !double.IsFinite(speedKmH) || speedKmH is < MinSpeedKmH or > MaxSpeedKmH)
            throw new InvalidOperationException("Размер или скорость торнадо за пределами допустимых значений.");
        var tornado = new Tornado
        {
            Id = world.City.NewId(), StartedAt = world.Clock.Now, Route = route.ToList(), Diameter = diameter,
            SpeedKmH = speedKmH, Position = MapPosition.Center(route[0])
        };
        world.City.Incidents.Tornadoes.Add(tornado);
        Log(world, "Торнадо запущен.");
        return tornado;
    }

    // Кладёт посаженное дерево на соседнюю дорогу, сохраняет его исходное место и закрывает проезд.
    public static FallenTree FallTree(World world, Guid treeId, RoadCell? destination = null)
    {
        var tree = world.PlacedTrees.Find(item => item.Id == treeId)
            ?? throw new InvalidOperationException("Выберите посаженное дерево рядом с дорогой.");
        if (tree.IsFallen) throw new InvalidOperationException("Это дерево уже повалено.");
        var source = new RoadCell(tree.X, tree.Y);
        var roads = RoadNetwork.AdjacentCells(source)
            .Where(cell => world.RoadNetwork.Roads.ContainsKey(cell) && !world.RoadNetwork.IsClosedToVehicles(cell)).ToArray();
        if (roads.Length == 0 || destination is { } road && !roads.Contains(road))
            throw new InvalidOperationException("У дерева нет соседней дороги, которую можно перекрыть.");
        var incident = new FallenTree(world.City.NewId(), source, destination ?? roads[0], tree.Type,
            world.Clock.Now, tree.Id, tree.Name);
        world.PlacedTrees.Remove(tree);
        world.City.Incidents.FallenTrees.Add(incident);
        world.RoadNetwork.SetVehicleClosure(incident.Road, true);
        Log(world, "Упавшее дерево перекрыло дорогу.");
        return incident;
    }

    // Определяет доступные для поломки виды транспорта. Служебные машины продолжают работать штатно.
    public static bool CanBreakVehicle(Vehicle vehicle) => vehicle.Kind is VehicleKind.Car or VehicleKind.Bus;

    // Останавливает машину, сохраняет поломку и помечает текущую поездку как заблокированную до ремонта.
    public static VehicleBreakdown BreakVehicle(World world, Guid vehicleId)
    {
        var state = world.City.Incidents;
        var vehicle = world.City.Vehicles.Find(item => item.Id == vehicleId)
            ?? throw new InvalidOperationException("Выберите автомобиль или автобус.");
        if (!CanBreakVehicle(vehicle))
            throw new InvalidOperationException("Поломка доступна только для автомобилей и автобусов.");
        if (state.IsBroken(vehicleId))
            throw new InvalidOperationException("Эта машина уже сломана.");
        var incident = new VehicleBreakdown(world.City.NewId(), vehicleId, world.Clock.Now);
        state.Breakdowns.Add(incident);
        if (vehicle.Journey is { IsFinished: false } trip)
        {
            trip.Status = JourneyStatus.Blocked;
            trip.Problem = "Машина сломана. Ожидание ремонта.";
            trip.NetworkRevision = -1;
        }
        Log(world, "Машина сломалась.");
        return incident;
    }

    // Проверяет свободную клетку и создаёт свалку с заданной зоной влияния.
    public static DumpSite PlaceDump(World world, RoadCell cell, int radius)
    {
        if (radius is < 1 or > MaxDumpRadius)
            throw new InvalidOperationException("Радиус свалки за пределами допустимых значений.");
        if (!CanPlaceDump(world, cell))
            throw new InvalidOperationException("Выберите свободную клетку суши для свалки.");
        var incident = new DumpSite(world.City.NewId(), cell, radius, world.Clock.Now);
        world.City.Incidents.Dumps.Add(incident);
        Log(world, "На карте появилась свалка.");
        return incident;
    }

    // Проверяет место для свалки одинаково при ручном и случайном размещении.
    internal static bool CanPlaceDump(World world, RoadCell cell)
    {
        var grid = new ConstructionGrid(world);
        var (x, y) = grid.GetWorldPosition(cell.X, cell.Y);
        return Inside(world, cell) && world.GetCell(x, y) is { Terrain: not TerrainType.Water } &&
            !world.RoadNetwork.Roads.ContainsKey(cell) && !world.City.Buildings.Any(b => b.Cell == cell) &&
            !world.PlacedTrees.Any(t => t.X == cell.X && t.Y == cell.Y) &&
            !world.Ponds.Any(pond => cell.X >= pond.X && cell.Y >= pond.Y &&
                cell.X < pond.X + pond.Width && cell.Y < pond.Y + pond.Height) &&
            !world.City.Incidents.Dumps.Any(dump => dump.Cell == cell);
    }

    // Завершает выбранный инцидент и снимает его активные ограничения.
    public static bool Resolve(World world, Guid id)
    {
        var state = world.City.Incidents;
        if (state.Tornadoes.RemoveAll(item => item.Id == id) != 0)
            Log(world, "Торнадо остановлен.");
        else if (state.FallenTrees.Find(item => item.Id == id) is { } tree)
        {
            ReopenRoad(world, tree);
            Log(world, "Упавшее дерево убрано. Проезд открыт.");
        }
        else if (state.Breakdowns.RemoveAll(item => item.Id == id) != 0)
            Log(world, "Машина починена.");
        else if (state.Dumps.RemoveAll(item => item.Id == id) != 0)
            Log(world, "Свалка убрана.");
        else return false;
        return true;
    }

    // Возвращает дерево на исходную клетку и открывает дорогу после успешного размещения.
    public static PlacedTree RestoreFallenTree(World world, Guid id)
    {
        var incident = world.City.Incidents.FallenTrees.Find(item => item.Id == id)
            ?? throw new InvalidOperationException("Этот завал уже устранён.");
        var source = incident.Source;
        if (world.City.Incidents.Dumps.Any(dump => dump.Cell == source))
            throw new InvalidOperationException("Исходную клетку занимает свалка.");
        if (incident.OriginalTreeId is { } treeId && world.PlacedTrees.Any(tree => tree.Id == treeId))
            throw new InvalidOperationException("Это дерево уже размещено на карте.");

        var tree = new NaturePlacementService(world).PlaceTree(source.X, source.Y, incident.Type ?? TreeModelType.Spruce);
        if (incident.OriginalTreeId is { } originalId) tree.Id = originalId;
        if (incident.OriginalTreeName is { } name) tree.Name = name;
        ReopenRoad(world, incident);
        Log(world, "Дерево возвращено на прежнее место. Проезд открыт.");
        return tree;
    }

    // Убирает запись о завале и снова разрешает проезд через клетку.
    private static void ReopenRoad(World world, FallenTree incident)
    {
        world.City.Incidents.FallenTrees.Remove(incident);
        world.RoadNetwork.SetVehicleClosure(incident.Road, false);
    }

    // Проверяет, что строительная клетка находится внутри карты.
    internal static bool Inside(World world, RoadCell cell) =>
        cell.X >= 0 && cell.Y >= 0 && cell.X < world.TotalCellWidth / ConstructionGrid.CellSize &&
        cell.Y < world.TotalCellHeight / ConstructionGrid.CellSize;

    // Записывает событие инцидента в журнал с текущим игровым временем.
    internal static void Log(World world, string message)
    {
        world.City.Log(world.Clock.Now, message);
    }
}
