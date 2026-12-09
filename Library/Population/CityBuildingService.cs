using Library.Commerce;
using Library.Construction;
using Library.ConstructionIndustry;
using Library.Education;
using Library.Finance;
using Library.Healthcare;
using Library.Integration;
using Library.Models;
using Library.Personnel;
using Library.Textile;
using Library.Transport;
using Library.PoliceService;
using Library.FireService;

namespace Library.Population;

public sealed class CityBuildingService
{
    internal const int WorkplaceCapacity = 20;
    private static decimal GetBuildingCost(BuildingKind kind)
    {
        return kind switch
        {
            BuildingKind.Home => 10_000m,
            BuildingKind.Workplace => 15_000m,
            BuildingKind.School => 25_000m,
            BuildingKind.College => 40_000m,
            BuildingKind.University => 60_000m,
            BuildingKind.BusStop => 2_000m,
            BuildingKind.TransitControlCenter => 30_000m,
            BuildingKind.Seaport => 80_000m,
            BuildingKind.Airport => 100_000m,
            BuildingKind.FactoryWorkshop => 25_000m,
            BuildingKind.AutoPlant => 60_000m,
            //стоимость коммерческих объектов
            BuildingKind.Shop => 12_000m,
            BuildingKind.Cafe => 18_000m,
            BuildingKind.GasStation => 30_000m,
            //стоимость предприятий строительной промышленности
            BuildingKind.CementPlant => 35_000m,
            BuildingKind.ConcretePlant => 30_000m,
            BuildingKind.BrickFactory => 25_000m,
            BuildingKind.ConstructionCompany => 20_000m,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
    public CityBuilding PlaceHome(World world, RoadCell cell, HousingType type, int floors)
    {
        var housing = new HousingDetails { Type = type, Floors = floors, BuiltOn = world.Clock.Now, LastWearUpdate = world.Clock.Now };
        housing.Validate(world.Clock.Now);
        var home = Place(world, cell, BuildingKind.Home);
        home.Housing = housing;
        home.Name = $"{housing.Title} {world.City.Buildings.Count}";
        return home;
    }
    public CityBuilding Place(World world, RoadCell cell, BuildingKind kind) => Place(world, cell, kind, null);

    internal CityBuilding Place(World world, RoadCell cell, BuildingKind kind, string? name)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        decimal cost = GetBuildingCost(kind);

        if (world.City.Finance.Balance < cost)
            throw new InvalidOperationException(
                $"Недостаточно средств. Строительство стоит {cost}, доступно {world.City.Finance.Balance}.");
        var terrainFailure = new RoadConstructionService(world).CheckTerrain(cell);
        if (terrainFailure != null) throw new InvalidOperationException(terrainFailure.Message);
        if (world.RoadNetwork.Roads.ContainsKey(cell)) throw new InvalidOperationException("Клетка занята дорогой. Здание нужно поставить в свободной клетке сбоку от дороги.");
        var existing = world.City.Buildings.FirstOrDefault(b => b.Cell == cell);
        if (existing != null) throw new InvalidOperationException($"Здесь уже находится «{existing.Name}». Выберите другую клетку или снесите это здание.");
        RoadCell? entrance = RoadNetwork.AdjacentCells(cell).Where(world.RoadNetwork.Roads.ContainsKey)
            .Select(c => (RoadCell?)c).FirstOrDefault();
        if (entrance is null) throw new InvalidOperationException("Рядом со зданием нет дороги.");
        if (kind == BuildingKind.Seaport && !ScheduledTransportService.HasWaterAccess(world, cell))
            throw new InvalidOperationException("Морской порт нужно поставить на суше у берега: хотя бы одна его сторона должна соседствовать с водой, а рядом должна быть дорога.");
        if (kind == BuildingKind.TransitControlCenter && world.City.Buildings.Any(b => b.Kind == BuildingKind.TransitControlCenter))
            throw new InvalidOperationException("В городе уже есть главное здание управления автобусными маршрутами.");
        var building = new CityBuilding
        {
            Id = world.City.NewId(), Kind = kind, Cell = cell, Entrance = entrance.Value,
            Name = name ?? $"{Title(kind)} {world.City.Buildings.Count + 1}",
            Capacity = kind switch
            {
                BuildingKind.Home => 8,
                BuildingKind.Workplace => 20,
                BuildingKind.MedicalClinic => 20,
                BuildingKind.MedicalHospital => 20,
                BuildingKind.FactoryWorkshop => 30,
                BuildingKind.AutoPlant => 100,
                //число рабочих мест в коммерческих объектах
                BuildingKind.Shop => 4,
                BuildingKind.Cafe => 5,
                BuildingKind.GasStation => 3,
                //число рабочих мест на предприятиях строительной промышленности
                BuildingKind.CementPlant => 12,
                BuildingKind.ConcretePlant => 10,
                BuildingKind.BrickFactory => 10,
                BuildingKind.ConstructionCompany => 15,
                _ => 30
            },
            RequiredEducation = kind switch
            {
                BuildingKind.College or BuildingKind.University => EducationLevel.Secondary,
                BuildingKind.AutoPlant => EducationLevel.Secondary,
                _ => EducationLevel.None
            },
            AwardedEducation = kind switch { BuildingKind.School => EducationLevel.Secondary,
                BuildingKind.College => EducationLevel.Vocational, BuildingKind.University => EducationLevel.Higher, _ => EducationLevel.None },
            StudyDaysRequired = kind switch { BuildingKind.College => 180, BuildingKind.University => 360, _ => 180 }
        };
        if (kind == BuildingKind.Airport) building.Capacity = ScheduledTransportService.PlaneCapacity;
        if (kind == BuildingKind.Seaport) building.Capacity = ScheduledTransportService.ShipCapacity;
        world.City.Buildings.Add(building);
        world.City.Revision++;

        var financeService = new FinanceService();
        financeService.AddExpense(
            world.City.Finance,
            cost,
            $"Строительство: {building.Name}",
            world.Clock.Now);

        world.City.Log(world.Clock.Now, $"Построено: {building.Name}.");
        return building;
    }

    public void Remove(World world, Guid id)
    {
        var building = world.City.Buildings.SingleOrDefault(b => b.Id == id);
        if (building is null) return;
        ScheduledTransportService.CancelForRemovedTerminal(world, id);
        TransitService.RemoveStop(world, id);
        PersonnelService.RemoveSite(world, id);
        TextileFactoryService.Remove(world, id);
        MedicalFacilityService.Remove(world, id);
        EducationFacilityService.Remove(world, id);
        FireStationService.Remove(world, id);
        PoliceFacilityService.Remove(world, id);
        CommerceService.Remove(world, id);
        ConstructionIndustryService.Remove(world, id);

        Library.Industry.IndustryService.RemoveForBuilding(world, id);
        world.City.Buildings.Remove(building);
        foreach (var household in world.City.Households.Where(h => h.HomeId == id)) household.HomeId = null;
        foreach (var resident in world.City.Residents)
        {
            if (resident.CurrentBuildingId == id) resident.CurrentBuildingId = null;
            if (resident.Employment?.WorkplaceId == id) resident.Employment = null;
            if (resident.Education.SchoolId == id) resident.Education.SchoolId = null;
        }
        world.City.Revision++;
        world.City.Log(world.Clock.Now, $"Снесено: {building.Name}.");
    }

    public static string Title(BuildingKind kind) => kind switch
    {
        BuildingKind.Home => "Дом", BuildingKind.Workplace => "Предприятие", BuildingKind.School => "Школа",
        BuildingKind.College => "Колледж", BuildingKind.University => "Университет",
        BuildingKind.Airport => "Аэропорт", BuildingKind.Seaport => "Морской порт", BuildingKind.BusStop => "Автобусная остановка",
        BuildingKind.TransitControlCenter => "Управление общественного транспорта",
        BuildingKind.FactoryWorkshop => "Цех завода",
        BuildingKind.AutoPlant => "Автозавод",
        //названия коммерческих объектов
        BuildingKind.Shop => "Магазин",
        BuildingKind.Cafe => "Кафе",
        BuildingKind.GasStation => "Автозаправка",
        //названия предприятий строительной промышленности
        BuildingKind.CementPlant => "Цементный завод",
        BuildingKind.ConcretePlant => "Бетонный завод",
        BuildingKind.BrickFactory => "Кирпичный завод",
        BuildingKind.ConstructionCompany => "Строительная организация",
        _ => "Здание"
    };

    public static CityBuilding? Find(World world, Guid? id)
    {
        if (id is null) return null;
        var own = world.City.Buildings.FirstOrDefault(b => b.Id == id);
        if (own != null) return own;
        var site = world.ActivitySites.GetSites(world).FirstOrDefault(s => s.Id == id);
        if (site is null) return null;
        return new CityBuilding { Id = site.Id, Name = site.Name, Entrance = site.Entrance, Cell = site.Entrance,
            Capacity = site.Capacity, Kind = site.Kind switch { ActivitySiteKind.Home => BuildingKind.Home,
                ActivitySiteKind.Work => BuildingKind.Workplace, _ => BuildingKind.School }, AwardedEducation = EducationLevel.Secondary };
    }
}
