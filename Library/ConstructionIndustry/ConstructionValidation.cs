using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.ConstructionIndustry;

//проверка корректности данных строительной промышленности при сохранении и загрузке
internal static class ConstructionValidation
{
    internal static void Validate(World world, IReadOnlyDictionary<Guid, CityBuilding> buildings)
    {
        var state = world.City.ConstructionIndustry;
        if (state == null || state.Facilities == null || state.Materials == null || state.Projects == null || state.History == null ||
            state.Facilities.Count > ConstructionCatalog.FacilityLimit || state.History.Count > ConstructionIndustryService.HistoryLimit ||
            state.LastProcessedHour < 0 || state.LastProcessedHour > world.Clock.ElapsedTicks / TimeSpan.TicksPerHour ||
            !ValidNumber(state.TotalProduced) || state.ProjectsCompleted < 0)
            throw Invalid("Некорректное состояние модуля.");

        var ids = new HashSet<Guid>();
        var usedBuildings = new HashSet<Guid>();
        foreach (var facility in state.Facilities)
        {
            if (facility == null || facility.Id == Guid.Empty || !ids.Add(facility.Id) || !usedBuildings.Add(facility.BuildingId) ||
                !Enum.IsDefined(facility.Type) || !buildings.TryGetValue(facility.BuildingId, out var building) ||
                building.Kind != ConstructionIndustryService.KindFor(facility.Type) || !ValidNumber(facility.ProducedTotal))
                throw Invalid("Некорректные данные предприятия.");
        }

        //проверяем склад материалов
        foreach (var pair in state.Materials)
        {
            if (!Enum.IsDefined(pair.Key) || !ValidNumber(pair.Value) ||
                pair.Value > ConstructionCatalog.WarehouseCapacity + 0.001)
                throw Invalid("Некорректный запас материалов.");
        }

        //проверяем проекты
        var projectIds = new HashSet<Guid>();
        foreach (var project in state.Projects)
        {
            if (project == null || project.Id == Guid.Empty || !projectIds.Add(project.Id) || !Enum.IsDefined(project.Type) ||
                !Enum.IsDefined(project.Status) || project.MaterialsSpent == null || string.IsNullOrWhiteSpace(project.Name) ||
                project.Name.Length > 200 || project.RequiredWork <= 0 || !ValidNumber(project.Progress) ||
                project.Progress > project.RequiredWork + 0.001 || project.Reward < 0 ||
                project.CreatedAt < GameClock.Epoch || project.CreatedAt > world.Clock.Now.AddDays(1) ||
                project.CompletedAt is { } done && (done < project.CreatedAt || done > world.Clock.Now.AddDays(1)))
                throw Invalid("Некорректные данные строительного проекта.");
            foreach (var pair in project.MaterialsSpent)
                if (!Enum.IsDefined(pair.Key) || !ValidNumber(pair.Value))
                    throw Invalid("Некорректный расход материалов проекта.");
        }

        //проверяем записи истории
        foreach (var record in state.History)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.Kind) || record.Kind.Length > 100 ||
                string.IsNullOrWhiteSpace(record.Message) || record.Message.Length > 350 ||
                record.Date < GameClock.Epoch || record.Date > world.Clock.Now.AddDays(1))
                throw Invalid("Некорректная запись истории.");
        }
    }

    private static bool ValidNumber(double value) => double.IsFinite(value) && value >= 0;
    private static InvalidDataException Invalid(string message) => new("Строительная промышленность. " + message);
}
