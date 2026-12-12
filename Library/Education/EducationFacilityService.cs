using Library.Models;
using Library.Personnel;
using Library.Population;

namespace Library.Education;

public sealed class EducationFacilityService
{
    internal const int FacilityLimit = 64;
    internal const int HistoryLimit = 100;

    public EducationFacility Place(World world, RoadCell cell, BuildingKind kind)
    {
        if (kind is not (BuildingKind.School or BuildingKind.College or BuildingKind.University))
            throw new ArgumentException("Выберите учебное заведение: школа, колледж или университет.");

        var state = world.City.Education;
        PersonnelService.EnsureRoom(state.Facilities.Count, 1, FacilityLimit);

        var building = new CityBuildingService().Place(world, cell, kind);
        var facility = new EducationFacility { BuildingId = building.Id };
        state.Facilities.Add(facility);
        Record(world, facility, $"{building.Name} открыто.");
        state.Touch();
        return facility;
    }

    public static EducationFacility Get(World world, Guid buildingId) =>
        world.City.Education.Facilities.FirstOrDefault(f => f.BuildingId == buildingId)
        ?? throw new InvalidOperationException("Учебное заведение снесено или недоступно.");

    public static EducationFacility? Find(World world, Guid buildingId) =>
        world.City.Education.Facilities.FirstOrDefault(f => f.BuildingId == buildingId);

    public static IReadOnlyList<EducationFacilitySummary> Describe(World world, Guid? buildingId = null)
    {
        var facilities = world.City.Education.Facilities
            .Where(f => !buildingId.HasValue || f.BuildingId == buildingId).ToArray();
        if (facilities.Length == 0) return Array.Empty<EducationFacilitySummary>();

        var ids = facilities.Select(f => f.BuildingId).ToHashSet();
        var buildings = world.City.Buildings.Where(b => ids.Contains(b.Id)).ToDictionary(b => b.Id);
        var students = world.City.Residents
            .Where(r => r.IsAlive && r.Education.SchoolId is Guid sid && ids.Contains(sid))
            .ToLookup(r => r.Education.SchoolId!.Value);

        return facilities.Select(f =>
        {
            var b = buildings[f.BuildingId];
            int enrolled = students[f.BuildingId].Count();
            return new EducationFacilitySummary(
                BuildingId: b.Id,
                Name: b.Name,
                Kind: b.Kind,
                Cell: b.Cell,
                AwardedEducation: b.AwardedEducation,
                Capacity: b.Capacity,
                Students: enrolled,
                Enrolled: f.Stats.Enrolled,
                Graduated: f.Stats.Graduated,
                Enabled: f.Enabled);
        }).ToArray();
    }

    public void SetEnabled(World world, Guid buildingId, bool enabled)
    {
        var facility = Get(world, buildingId);
        if (facility.Enabled == enabled) return;
        facility.Enabled = enabled;
        Record(world, facility, enabled ? "Заведение открыто." : "Заведение закрыто.");
        world.City.Education.Touch();
    }

    public static string? DemolitionImpact(World world, Guid buildingId)
    {
        var facility = Find(world, buildingId);
        if (facility == null) return null;
        int students = world.City.Residents.Count(r => r.IsAlive && r.Education.SchoolId == buildingId);
        return $"При сносе ученики ({students}) будут отчислены, места освобождены.";
    }

    internal static void Remove(World world, Guid buildingId)
    {
        var state = world.City.Education;
        if (state.Facilities.RemoveAll(f => f.BuildingId == buildingId) > 0)
            state.Touch();

        foreach (var resident in world.City.Residents.Where(r => r.Education.SchoolId == buildingId))
            resident.Education.SchoolId = null;
    }

    internal static void Record(World world, EducationFacility facility, string message)
    {
        facility.History.Add(new(world.Clock.Now, message));
        if (facility.History.Count > HistoryLimit) facility.History.RemoveAt(0);
    }

    internal static void RegisterGraduate(World world, Guid schoolId, string studentName)
    {
        var facility = Find(world, schoolId);
        if (facility == null) return;

        facility.Stats.Graduated++;
        Record(world, facility, $"{studentName} завершил(а) обучение.");
        world.City.Education.Touch();
    }

    internal static void RegisterEnrollment(World world, Guid schoolId, string studentName)
    {
        var facility = Find(world, schoolId);
        if (facility == null) return;
        facility.Stats.Enrolled++;
        world.City.Education.Touch();
    }
}

public sealed record EducationFacilitySummary(
    Guid BuildingId, string Name, BuildingKind Kind, RoadCell Cell,
    EducationLevel AwardedEducation, int Capacity, int Students,
    long Enrolled, long Graduated, bool Enabled)
{
    public string KindLabel => Kind switch
    {
        BuildingKind.School => "Школа",
        BuildingKind.College => "Колледж",
        BuildingKind.University => "Университет",
        _ => "—"
    };
    public string EducationLabel => AwardedEducation switch
    {
        EducationLevel.Secondary => "Среднее",
        EducationLevel.Vocational => "Среднее специальное",
        EducationLevel.Higher => "Высшее",
        _ => "—"
    };
    public string CellLabel => $"{Cell.X},{Cell.Y}";
    public string StudentsLabel => $"{Students}/{Capacity}";
    public string StatusLabel => Enabled ? "Открыто" : "Закрыто";
}