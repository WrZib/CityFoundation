using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Transport;

namespace Library.Healthcare;

public sealed class MedicalFacilityService
{
    internal const int FacilityLimit = 64; //Лимит мед.учреждений
    internal const int HistoryLimit = 100; //Лимит истории

    public MedicalFacility Place(World world, RoadCell cell, FacilityType type)
    {
        var state = world.City.Healthcare;
        var profile = HealthcareCatalog.Profile(type);

        PersonnelService.EnsureRoom(state.Facilities.Count, 1, FacilityLimit);
        var staff = BuildStaff(profile);
        PersonnelService.CheckMedicalRoom(world.City.Personnel,   //Метод проверки перед постройкой
            departments: 1,
            divisions: staff.Select(s => s.DivisionName).Distinct().Count(),
            jobs: staff.Count,
            seats: staff.Sum(s => s.Count));

        var name = $"{profile.Name} {world.City.Buildings.Count + 1}";

        var buildingKind = type == FacilityType.Hospital ? BuildingKind.MedicalHospital : BuildingKind.MedicalClinic;
        var building = new CityBuildingService().Place(world, cell, buildingKind, name); //Здание

        new PersonnelService().CreateMedicalStaff(world, building, staff); //Кадры

        var facility = new MedicalFacility
        {
            BuildingId = building.Id,
            Type = type,
            Departments = profile.Departments.ToList(),
            Beds = profile.Beds,
            Occupied = 0,
            SlotsPerMinute = profile.SlotsPerMinute
        };
        state.Facilities.Add(facility);

        CreateAmbulanceCrews(world, facility, profile);

        Record(world, facility, $"{profile.Name} введена в эксплуатацию.");
        state.Touch();
        return facility;
    }

    private static List<PersonnelService.MedicalStaffSpec> BuildStaff(HealthcareCatalog.FacilityProfile profile)
    {
        var result = new List<PersonnelService.MedicalStaffSpec>();
        foreach (var (spec, count) in profile.Specializations)
        {
            string deptName = spec switch
            {
                MedicalSpecialization.Therapist => "Терапия",
                MedicalSpecialization.Pediatrician => "Педиатрия",
                MedicalSpecialization.Surgeon => "Хирургия",
                MedicalSpecialization.Cardiologist => "Кардиология",
                MedicalSpecialization.Neurologist => "Неврология",
                MedicalSpecialization.Traumatologist => "Травматология",
                MedicalSpecialization.Anesthesiologist => "Реанимация",
                MedicalSpecialization.Paramedic => "Скорая помощь",
                _ => "Прочее"
            };

            string jobName = spec switch
            {
                MedicalSpecialization.Therapist => "Терапевт",
                MedicalSpecialization.Pediatrician => "Педиатр",
                MedicalSpecialization.Surgeon => "Хирург",
                MedicalSpecialization.Cardiologist => "Кардиолог",
                MedicalSpecialization.Neurologist => "Невролог",
                MedicalSpecialization.Traumatologist => "Травматолог",
                MedicalSpecialization.Anesthesiologist => "Анестезиолог",
                MedicalSpecialization.Paramedic => "Фельдшер",
                _ => "Врач"
            };

            result.Add(new PersonnelService.MedicalStaffSpec(
                DivisionName: deptName,
                JobName: jobName,
                Role: MapRole(spec),
                Education: spec == MedicalSpecialization.Paramedic ? EducationLevel.Vocational : EducationLevel.Higher,
                Count: count));
        }
        return result;
    }

    private static JobRole MapRole(MedicalSpecialization spec) => spec switch
    {
        MedicalSpecialization.Paramedic => JobRole.Paramedic,
        MedicalSpecialization.Anesthesiologist => JobRole.Doctor,
        MedicalSpecialization.Cardiologist => JobRole.Doctor,
        MedicalSpecialization.Neurologist => JobRole.Doctor,
        MedicalSpecialization.Pediatrician => JobRole.Doctor,
        MedicalSpecialization.Surgeon => JobRole.Doctor,
        MedicalSpecialization.Therapist => JobRole.Doctor,
        MedicalSpecialization.Traumatologist => JobRole.Doctor,
        _ => JobRole.General
    };

    /// <summary>
    /// Создание бригады скорой помощи
    /// </summary>
    /// <param name="world">мир</param>
    /// <param name="facility">здание, к которому приклерлена</param>
    /// <param name="profile">карточка интересующего здания</param>
    private static void CreateAmbulanceCrews(World world, MedicalFacility facility, HealthcareCatalog.FacilityProfile profile)
    {
        if (profile.AmbulanceKinds.Count == 0) return;
        var building = world.City.Buildings.First(b => b.Id == facility.BuildingId);

        foreach (var (kind, count) in profile.AmbulanceKinds)
        {
            for (int i = 0; i < count; i++)
            {
                var vehicle = new Vehicle
                {
                    Id = world.City.NewId(),
                    Kind = VehicleKind.Ambulance,
                    CurrentBuildingId = building.Id,
                    Position = MapPosition.Center(building.Entrance),
                    Capacity = 3,
                    MaximumSpeedKmH = 80
                };
                world.City.Vehicles.Add(vehicle);
                facility.AmbulanceVehicleIds.Add(vehicle.Id);

                var crew = new AmbulanceCrew
                {
                    Id = world.City.NewId(),
                    FacilityId = facility.BuildingId,
                    VehicleId = vehicle.Id,
                    Kind = kind,
                    Status = CrewStatus.NotOnCall
                };
                world.City.Healthcare.Crews.Add(crew);
            }
        }
    }

    /// <summary>
    /// Получение постройки
    /// </summary>
    /// <param name="world">мир</param>
    /// <param name="buildingId">номер постройки</param>
    /// <returns>мед.учреждение</returns>
    /// <exception cref="InvalidOperationException">недоступно или снесено</exception>
    public static MedicalFacility Get(World world, Guid buildingId) =>
        world.City.Healthcare.Facilities.FirstOrDefault(f => f.BuildingId == buildingId)
        ?? throw new InvalidOperationException("Учреждение снесено или недоступно.");

    /// <summary>
    /// Поиск мед.учреждения
    /// </summary>
    /// <param name="world">мир</param>
    /// <param name="buildingId">номер постройки</param>
    /// <returns>мед.учреждение?</returns>
    public static MedicalFacility? Find(World world, Guid buildingId) =>
        world.City.Healthcare.Facilities.FirstOrDefault(f => f.BuildingId == buildingId);

    public static IReadOnlyList<MedicalFacilitySummary> Describe(World world, Guid? buildingId = null)
    {
        var facilities = world.City.Healthcare.Facilities
            .Where(f => !buildingId.HasValue || f.BuildingId == buildingId).ToArray();
        if (facilities.Length == 0) return Array.Empty<MedicalFacilitySummary>();

        var ids = facilities.Select(f => f.BuildingId).ToHashSet();
        var buildings = world.City.Buildings.Where(b => ids.Contains(b.Id)).ToDictionary(b => b.Id);
        var staffing = world.City.Personnel.Positions.ToLookup(p => p.SiteId);
        var sites = world.City.Personnel.Sites.Where(s => ids.Contains(s.BuildingId)).ToDictionary(s => s.BuildingId);
        var employed = world.City.Residents.Where(r => r.IsAlive && r.Employment?.StaffPositionId != null)
            .ToLookup(r => r.Employment!.WorkplaceId);

        return facilities.Select(f =>
        {
            var building = buildings[f.BuildingId];
            var site = sites[f.BuildingId];
            return new MedicalFacilitySummary(
                BuildingId: building.Id,
                Name: building.Name,
                Type: f.Type,
                Cell: building.Cell,
                HasRoad: world.RoadNetwork.Roads.ContainsKey(building.Entrance),
                Beds: f.Beds,
                Occupied: f.Occupied,
                QueueLength: f.Queue.Count,
                EmergencyQueueLength: f.EmergencyQueue.Count,
                Seats: staffing[site.Id].Count(),
                Employed: employed[building.Id].Count(),
                Crews: world.City.Healthcare.Crews.Count(c => c.FacilityId == building.Id));
        }).ToArray();
    }

    public static string? DemolitionImpact(World world, Guid buildingId)
    {
        var facility = Find(world, buildingId);
        if (facility == null) return null;
        int waiting = facility.Queue.Count + facility.EmergencyQueue.Count;
        int crews = world.City.Healthcare.Crews.Count(c => c.FacilityId == buildingId);
        return $"При сносе пациенты ({waiting}) будут выписаны, бригады ({crews}) распущены, назначения освобождены.";
    }

    internal static void Remove(World world, Guid buildingId)
    {
        var state = world.City.Healthcare;
        var facility = state.Facilities.FirstOrDefault(f => f.BuildingId == buildingId);
        if (facility == null) return;
        state.Crews.RemoveAll(c => c.FacilityId == buildingId);
        state.Facilities.Remove(facility);
        state.Touch();
    }

    internal static void Record(World world, MedicalFacility facility, string message)
    {
        facility.History.Add(new(world.Clock.Now, message));
        if (facility.History.Count > HistoryLimit) facility.History.RemoveAt(0);
    }
}

public sealed record MedicalFacilitySummary(
    Guid BuildingId, string Name, FacilityType Type, RoadCell Cell, bool HasRoad,
    int Beds, int Occupied, int QueueLength, int EmergencyQueueLength,
    int Seats, int Employed, int Crews)
{
    public string TypeLabel => Type switch
    {
        FacilityType.Clinic => "Поликлиника",
        FacilityType.Hospital => "Городская больница",
        FacilityType.PrivateHospital => "Частная больница",
        FacilityType.SpecializedCenter => "Медцентр",
        _ => "—"
    };
    public string CellLabel => $"{Cell.X},{Cell.Y}";
    public string HasRoadLabel => HasRoad ? "да" : "нет";
    public string BedsLabel => $"{Occupied}/{Beds}";
    public string QueueLabel => $"{QueueLength} / {EmergencyQueueLength}";
    public string Staffing => Seats == 0 ? "0/0" : $"{Employed}/{Seats}";
}