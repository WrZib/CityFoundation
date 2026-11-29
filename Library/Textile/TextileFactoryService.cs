using Library.Models;
using Library.Personnel;
using Library.Population;

namespace Library.Textile;

/// <summary>Connects the industrial model to the city's construction and staffing services.</summary>
public sealed class TextileFactoryService
{
    internal const int FactoryLimit = 64;
    internal const int LineLimit = 6;
    internal const int MachineLimit = 6;
    internal const int HistoryLimit = 100;

    public TextileFactory Place(World world, RoadCell cell)
    {
        var state = world.City.Textile;
        PersonnelService.EnsureRoom(state.Factories.Count, 1, FactoryLimit);
        PersonnelService.CheckFactoryRoom(world.City.Personnel);
        // After preflight succeeds, the remaining entities have fixed, valid initial parameters.
        var building = new CityBuildingService().Place(world, cell, BuildingKind.Workplace,
            $"Текстильная фабрика {world.City.Buildings.Count + 1}");
        new PersonnelService().CreateFactoryStaff(world, building);
        var factory = new TextileFactory { BuildingId = building.Id };
        foreach (var stage in Enum.GetValues<TextileStage>())
        {
            var workshop = new TextileWorkshop { Id = world.City.NewId(), Stage = stage };
            workshop.Lines.Add(NewLine(world, stage, "Линия 1"));
            factory.Workshops.Add(workshop);
        }
        state.Factories.Add(factory);
        Record(world, factory, "Фабрика введена в эксплуатацию. Созданы три цеха и штатное расписание.");
        return factory;
    }

    public static TextileFactory Get(World world, Guid buildingId) =>
        world.City.Textile.Factories.FirstOrDefault(f => f.BuildingId == buildingId) ??
        throw new InvalidOperationException("Текстильная фабрика снесена или недоступна.");

    public static TextileFactory? Find(World world, Guid buildingId) =>
        world.City.Textile.Factories.FirstOrDefault(f => f.BuildingId == buildingId);

    public static IReadOnlyList<TextileFactorySummary> Describe(World world, Guid? buildingId = null)
    {
        var factories = world.City.Textile.Factories.Where(f => !buildingId.HasValue || f.BuildingId == buildingId).ToArray();
        if (factories.Length == 0) return Array.Empty<TextileFactorySummary>();
        var ids = factories.Select(f => f.BuildingId).ToHashSet();
        var buildings = world.City.Buildings.Where(b => ids.Contains(b.Id)).ToDictionary(b => b.Id);
        var sites = world.City.Personnel.Sites.Where(s => ids.Contains(s.BuildingId)).ToDictionary(s => s.BuildingId);
        var staffing = world.City.Personnel.Positions.ToLookup(p => p.SiteId);
        var employed = world.City.Residents.Where(r => r.IsAlive && r.Employment?.StaffPositionId != null)
            .ToLookup(r => r.Employment!.WorkplaceId);
        var working = PersonnelService.WorkingAt(world, ids).ToLookup(w => w.WorkplaceId);
        return factories.Select(f =>
        {
            var building = buildings[f.BuildingId];
            var site = sites[f.BuildingId];
            return new TextileFactorySummary(building.Id, site.OrganizationId, building.Name, building.Cell,
                world.RoadNetwork.Roads.ContainsKey(building.Entrance), staffing[site.Id].Count(), employed[building.Id].Count(),
                working[building.Id].GroupBy(w => w.Role).ToDictionary(g => g.Key, g => g.Count()),
                f.Orders.Count(o => !o.Terminal), f.Orders.Count(o => o.CanProcess), f.LastMinuteWork);
        }).ToArray();
    }

    public void SetWorkshopEnabled(World world, Guid buildingId, Guid workshopId, bool enabled)
    {
        var factory = Get(world, buildingId);
        var workshop = GetWorkshop(factory, workshopId);
        if (workshop.Enabled == enabled) return;
        workshop.Enabled = enabled;
        Record(world, factory, $"{TextileCatalog.WorkshopName(workshop.Stage)}: {(enabled ? "включён" : "остановлен")}.");
    }

    public ProductionLine AddLine(World world, Guid buildingId, Guid workshopId, string name)
    {
        var factory = Get(world, buildingId);
        var workshop = GetWorkshop(factory, workshopId);
        var label = PersonnelService.CleanName(name);
        PersonnelService.EnsureRoom(workshop.Lines.Count, 1, LineLimit);
        var line = NewLine(world, workshop.Stage, label);
        workshop.Lines.Add(line);
        Record(world, factory, $"Добавлена линия «{label}».");
        return line;
    }

    public void SetLineEnabled(World world, Guid buildingId, Guid lineId, bool enabled)
    {
        var factory = Get(world, buildingId);
        var (_, line) = GetLine(factory, lineId);
        if (line.Enabled == enabled) return;
        line.Enabled = enabled;
        Record(world, factory, $"{line.Name}: {(enabled ? "доступна" : "остановлена")}.");
    }

    public TextileMachine AddMachine(World world, Guid buildingId, Guid lineId)
    {
        var factory = Get(world, buildingId);
        var (workshop, line) = GetLine(factory, lineId);
        PersonnelService.EnsureRoom(line.Machines.Count, 1, MachineLimit);
        var machine = NewMachine(world, workshop.Stage);
        line.Machines.Add(machine);
        Record(world, factory, $"{line.Name}: добавлена машина.");
        return machine;
    }

    public void SetMachineEnabled(World world, Guid buildingId, Guid lineId, Guid machineId, bool enabled)
    {
        var factory = Get(world, buildingId);
        var (_, line) = GetLine(factory, lineId);
        var machine = line.Machines.FirstOrDefault(m => m.Id == machineId) ??
            throw new InvalidOperationException("Выберите машину на выбранной линии.");
        if (machine.Enabled == enabled) return;
        machine.Enabled = enabled;
        Record(world, factory, $"{line.Name}: машина {(enabled ? "включена" : "остановлена")}.");
    }

    public static string? DemolitionImpact(World world, Guid buildingId)
    {
        var factory = Find(world, buildingId);
        if (factory == null) return null;
        var stock = factory.Warehouse.Lots.GroupBy(l => l.Material)
            .Select(g => WarehouseService.Describe(g.Key, g.Sum(l => l.Quantity))).ToArray();
        int orders = factory.Orders.Count(o => !o.Terminal);
        return $"При сносе запасы будут списаны, незавершённые заказы ({orders}) прекращены, назначения освобождены." +
            (stock.Length == 0 ? "" : "\n\nСклад: " + string.Join(", ", stock) + ".");
    }

    internal static void Remove(World world, Guid buildingId)
    {
        if (world.City.Textile.Factories.RemoveAll(f => f.BuildingId == buildingId) > 0)
            world.City.Textile.Touch();
    }

    internal static void Record(World world, TextileFactory factory, string message)
    {
        factory.History.Add(new(world.Clock.Now, message));
        if (factory.History.Count > HistoryLimit) factory.History.RemoveAt(0);
        world.City.Textile.Touch();
    }

    private static TextileWorkshop GetWorkshop(TextileFactory factory, Guid workshopId) =>
        factory.Workshops.FirstOrDefault(w => w.Id == workshopId) ?? throw new InvalidOperationException("Выберите цех.");

    private static (TextileWorkshop Workshop, ProductionLine Line) GetLine(TextileFactory factory, Guid lineId)
    {
        foreach (var workshop in factory.Workshops)
            if (workshop.Lines.FirstOrDefault(l => l.Id == lineId) is { } line)
                return (workshop, line);
        throw new InvalidOperationException("Выберите производственную линию.");
    }

    private static ProductionLine NewLine(World world, TextileStage stage, string name) =>
        new() { Id = world.City.NewId(), Name = name, Machines = [NewMachine(world, stage)] };

    private static TextileMachine NewMachine(World world, TextileStage stage) =>
        new() { Id = world.City.NewId(), Kind = TextileCatalog.Machine(stage) };
}

public sealed record TextileFactorySummary(Guid BuildingId, Guid OrganizationId, string Name, RoadCell Cell, bool HasRoad,
    int Seats, int Employed, IReadOnlyDictionary<JobRole, int> Working, int OpenOrders, int ActiveOrders, int LastMinuteWork)
{
    public double StaffingPercent => Seats == 0 ? 0 : 100.0 * Employed / Seats;
}
