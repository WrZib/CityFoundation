using Library.Models;
using Library.Population;

namespace Library.ConstructionIndustry;

//сервис управления предприятиями и проектами строительной промышленности
public sealed class ConstructionIndustryService
{
    internal const int HistoryLimit = 100;

    //строит предприятие строительной промышленности
    public ConstructionFacility Place(World world, RoadCell cell, ConstructionFacilityType type)
    {
        var state = world.City.ConstructionIndustry;
        if (state.Facilities.Count >= ConstructionCatalog.FacilityLimit)
            throw new InvalidOperationException("Достигнут лимит предприятий строительной промышленности.");
        var name = $"{ConstructionCatalog.TypeTitle(type)} {world.City.Buildings.Count + 1}";
        var building = new CityBuildingService().Place(world, cell, KindFor(type), name);
        var facility = new ConstructionFacility
        {
            Id = world.City.NewId(),
            BuildingId = building.Id,
            Type = type,
            Enabled = true
        };
        state.Facilities.Add(facility);
        state.Touch();
        world.City.Log(world.Clock.Now, $"Построено предприятие: {name}.");
        return facility;
    }

    //сопоставляет вид предприятия с типом здания
    public static BuildingKind KindFor(ConstructionFacilityType type) => type switch
    {
        ConstructionFacilityType.CementPlant => BuildingKind.CementPlant,
        ConstructionFacilityType.ConcretePlant => BuildingKind.ConcretePlant,
        ConstructionFacilityType.BrickFactory => BuildingKind.BrickFactory,
        ConstructionFacilityType.ConstructionCompany => BuildingKind.ConstructionCompany,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //ищет предприятие по зданию
    public static ConstructionFacility? Find(World world, Guid buildingId) =>
        world.City.ConstructionIndustry.Facilities.FirstOrDefault(f => f.BuildingId == buildingId);

    //возвращает предприятие или сообщает, что оно снесено
    public static ConstructionFacility Get(World world, Guid buildingId) =>
        Find(world, buildingId) ?? throw new InvalidOperationException("Предприятие снесено или недоступно.");

    //включает или останавливает предприятие
    public void SetEnabled(World world, Guid buildingId, bool enabled)
    {
        var facility = Get(world, buildingId);
        if (facility.Enabled == enabled) return;
        facility.Enabled = enabled;
        world.City.ConstructionIndustry.Touch();
    }

    //создаёт строительный проект и сразу списывает нужные материалы
    public ConstructionProject CreateProject(World world, ConstructionProjectType type)
    {
        var state = world.City.ConstructionIndustry;
        var required = ConstructionCatalog.RequiredMaterials(type);
        foreach (var pair in required)
        {
            double have = state.Materials.GetValueOrDefault(pair.Key);
            if (have + 0.0001 < pair.Value)
                throw new InvalidOperationException(
                    $"Недостаточно материала «{ConstructionCatalog.MaterialTitle(pair.Key)}»: нужно {pair.Value:F0}, есть {have:F1}.");
        }
        foreach (var pair in required)
            state.Materials[pair.Key] = Math.Max(0, state.Materials.GetValueOrDefault(pair.Key) - pair.Value);

        var project = new ConstructionProject
        {
            Id = world.City.NewId(),
            Name = $"{ConstructionCatalog.ProjectTitle(type)} {state.Projects.Count + 1}",
            Type = type,
            Status = ConstructionProjectStatus.InProgress,
            Progress = 0,
            RequiredWork = ConstructionCatalog.RequiredWork(type),
            MaterialsSpent = new Dictionary<BuildingMaterialType, double>(required),
            Reward = ConstructionCatalog.Reward(type),
            CreatedAt = world.Clock.Now
        };
        state.Projects.Add(project);
        state.Touch();
        AddHistory(state, world.Clock.Now, "Проект", $"Начат проект «{project.Name}». Материалы списаны со склада.");
        world.City.Log(world.Clock.Now, $"Начат строительный проект: {project.Name}.");
        return project;
    }

    //отменяет незавершённый проект
    public void CancelProject(World world, Guid projectId)
    {
        var state = world.City.ConstructionIndustry;
        var project = state.Projects.FirstOrDefault(p => p.Id == projectId)
            ?? throw new InvalidOperationException("Проект не найден.");
        if (project.Status != ConstructionProjectStatus.InProgress)
            throw new InvalidOperationException("Проект уже завершён или отменён.");
        project.Status = ConstructionProjectStatus.Cancelled;
        project.CompletedAt = world.Clock.Now;
        state.Touch();
        AddHistory(state, world.Clock.Now, "Проект", $"Проект «{project.Name}» отменён.");
    }

    //удаляет предприятие при сносе здания
    internal static void Remove(World world, Guid buildingId)
    {
        var state = world.City.ConstructionIndustry;
        if (state.Facilities.RemoveAll(f => f.BuildingId == buildingId) > 0) state.Touch();
    }

    //добавляет запись в историю отрасли
    internal static void AddHistory(ConstructionIndustryState state, DateTime date, string kind, string message)
    {
        state.History.Add(new ConstructionRecord { Date = date, Kind = kind, Message = message });
        if (state.History.Count > HistoryLimit) state.History.RemoveRange(0, state.History.Count - HistoryLimit);
    }

    //формирует список предприятий для интерфейса и тестов
    public static IReadOnlyList<ConstructionFacilitySummary> DescribeFacilities(World world)
    {
        var state = world.City.ConstructionIndustry;
        return state.Facilities.Select(f =>
        {
            var building = world.City.Buildings.FirstOrDefault(b => b.Id == f.BuildingId);
            int workers = world.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == f.BuildingId);
            return new ConstructionFacilitySummary(f.BuildingId, building?.Name ?? "Здание удалено", f.Type,
                ConstructionCatalog.TypeTitle(f.Type), building?.Cell ?? default, f.Enabled, workers, f.ProducedTotal);
        }).ToArray();
    }

    //формирует список проектов для интерфейса и тестов
    public static IReadOnlyList<ConstructionProjectSummary> DescribeProjects(World world)
    {
        var state = world.City.ConstructionIndustry;
        return state.Projects.Select(p =>
        {
            string materials = string.Join(", ", p.MaterialsSpent.Select(m =>
                $"{ConstructionCatalog.MaterialTitle(m.Key)} {m.Value:F0} {ConstructionCatalog.Unit(m.Key)}"));
            string status = p.Status switch
            {
                ConstructionProjectStatus.InProgress => "В работе",
                ConstructionProjectStatus.Completed => "Сдан",
                ConstructionProjectStatus.Cancelled => "Отменён",
                _ => p.Status.ToString()
            };
            return new ConstructionProjectSummary(p.Id, p.Name, ConstructionCatalog.ProjectTitle(p.Type), status,
                p.Progress, p.RequiredWork, materials, p.Reward);
        }).ToArray();
    }
}
