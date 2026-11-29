using Library.Models;
using Library.Simulation;

namespace Library.Population;

public enum HousingType { Detached, Apartment, HighRise }

/// <summary>One construction cell. An apartment accommodates one household, up to six residents.</summary>
public sealed class HousingDetails
{
    public HousingType Type { get; set; }
    public int Floors { get; set; } = 1;
    public DateTime BuiltOn { get; set; } = GameClock.Epoch;
    public DateTime LastWearUpdate { get; set; } = GameClock.Epoch;
    public double Wear { get; set; }
    public int ApartmentsPerFloor => Type == HousingType.Detached ? 1 : 2;
    public int Apartments => Type == HousingType.Detached ? 1 : Floors * ApartmentsPerFloor;
    public int ResidentsPerApartment => 6;
    public int Capacity => Apartments * ResidentsPerApartment;
    public double ServiceLifeYears => Type == HousingType.Detached ? 60 : 100;
    public bool Habitable => Wear < 100;
    public int AppearanceStage => Wear >= 80 ? 2 : Wear >= 40 ? 1 : 0;
    public string Title => Type switch { HousingType.Detached => "Частный дом", HousingType.Apartment => "Многоквартирный дом", _ => "Высотный дом" };

    public void Validate(DateTime now)
    {
        bool floorsValid = Type switch
        {
            HousingType.Detached => Floors == 1,
            HousingType.Apartment => Floors is >= 2 and <= 5,
            HousingType.HighRise => Floors is >= 6 and <= 9,
            _ => false
        };
        if (!floorsValid || !double.IsFinite(Wear) || Wear < 0 || Wear > 100 || BuiltOn > now ||
            BuiltOn < GameClock.Epoch || LastWearUpdate < BuiltOn || LastWearUpdate > now)
            throw new InvalidDataException("Некорректные характеристики жилого дома.");
    }
}

/// <summary>Read-only integration data. Utilities and city services own their supply, tariffs and response logic.</summary>
public sealed record HousingMetrics(Guid BuildingId, RoadCell Cell, RoadCell Entrance, int Floors,
    int Apartments, int Households, int Residents, int ResidentCapacity, int FreeApartments,
    double FloorAreaSquareMeters, double Wear, bool Habitable,
    double WaterCubicMetersPerDay, double ElectricityKwhPerDay, double WasteKgPerDay);

public sealed record ApartmentOccupancy(int Number, int Floor, Guid? HouseholdId, IReadOnlyList<Guid> ResidentIds);

public static class HousingService
{
    public static IReadOnlyList<ApartmentOccupancy> GetApartments(World world, CityBuilding home)
    {
        if (home.Housing == null) return Array.Empty<ApartmentOccupancy>();
        var living = world.City.Residents.Where(r => r.IsAlive).ToLookup(r => r.HouseholdId, r => r.Id);
        var families = world.City.Households.Where(h => h.HomeId == home.Id && h.ApartmentNumber != null && living[h.Id].Any())
            .ToDictionary(h => h.ApartmentNumber!.Value);
        return Enumerable.Range(1, home.Housing.Apartments).Select(number =>
        {
            families.TryGetValue(number, out var family);
            return new ApartmentOccupancy(number, (number - 1) / home.Housing.ApartmentsPerFloor + 1,
                family?.Id, family == null ? Array.Empty<Guid>() : living[family.Id].ToArray());
        }).ToArray();
    }
    public static int Residents(World world, Guid homeId)
    {
        var families = world.City.Households.Where(h => h.HomeId == homeId).Select(h => h.Id).ToHashSet();
        return world.City.Residents.Count(r => r.IsAlive && families.Contains(r.HouseholdId));
    }
    public static int Households(World world, Guid homeId)
    {
        var occupied = world.City.Residents.Where(r => r.IsAlive).Select(r => r.HouseholdId).ToHashSet();
        return world.City.Households.Count(h => h.HomeId == homeId && occupied.Contains(h.Id));
    }
    public static bool FamilyHasRoom(World world, CityBuilding home, Household family) =>
        (home.Housing == null || home.Housing.Habitable && family.MemberIds.Count(id => world.City.Residents.Any(r => r.Id == id && r.IsAlive)) < home.Housing.ResidentsPerApartment)
        && Residents(world, home.Id) < home.Capacity;

    public static HousingMetrics Describe(World world, CityBuilding home)
    {
        if (home.Kind != BuildingKind.Home) throw new ArgumentException("Выберите жилой дом.");
        int residents = Residents(world, home.Id), families = Households(world, home.Id);
        var housing = home.Housing;
        int floors = housing?.Floors ?? 1, apartments = housing?.Apartments ?? Math.Max(1, home.Capacity / 4);
        double cellMeters = world.CellSizeMeters * ConstructionGrid.CellSize;
        return new(home.Id, home.Cell, home.Entrance, floors, apartments, families, residents, home.Capacity,
            Math.Max(0, apartments - families), cellMeters * cellMeters * .7 * floors,
            housing?.Wear ?? 0, housing?.Habitable ?? true, residents * .2, residents * 4, residents * 1.1);
    }

    public static void Repair(World world, Guid homeId, double percentagePoints)
    {
        if (!double.IsFinite(percentagePoints) || percentagePoints <= 0 || percentagePoints > 100)
            throw new ArgumentOutOfRangeException(nameof(percentagePoints));
        var home = world.City.Buildings.Single(b => b.Id == homeId && b.Kind == BuildingKind.Home);
        if (home.Housing == null) throw new InvalidOperationException("Для старого дома не задана модель износа.");
        HousingWearSystem.Accrue(world, home);
        home.Housing.Wear = Math.Max(0, home.Housing.Wear - percentagePoints);
        world.City.Revision++;
        world.City.Log(world.Clock.Now, $"Ремонт: {home.Name}, износ {home.Housing.Wear:F1}%.");
    }

    /// <summary>Entry point for accidents and natural disasters. Existing households remain available for evacuation services.</summary>
    public static void ApplyDamage(World world, Guid homeId, double percentagePoints)
    {
        if (!double.IsFinite(percentagePoints) || percentagePoints <= 0 || percentagePoints > 100)
            throw new ArgumentOutOfRangeException(nameof(percentagePoints));
        var home = world.City.Buildings.Single(b => b.Id == homeId && b.Kind == BuildingKind.Home);
        if (home.Housing == null) throw new InvalidOperationException("Для старого дома не задана модель износа.");
        HousingWearSystem.Accrue(world, home);
        home.Housing.Wear = Math.Min(100, home.Housing.Wear + percentagePoints);
        world.City.Revision++;
        world.City.Log(world.Clock.Now, $"Повреждение: {home.Name}, износ {home.Housing.Wear:F1}%.");
    }
}

public sealed class HousingWearSystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        if (world.City.LastHousingWearDate == world.Clock.Now.Date) return;
        world.City.LastHousingWearDate = world.Clock.Now.Date;
        foreach (var home in world.City.Buildings.Where(b => b.Housing != null))
        {
            if ((world.Clock.Now - home.Housing!.LastWearUpdate).TotalDays >= 1) Accrue(world, home);
        }
    }

    internal static void Accrue(World world, CityBuilding home)
    {
        var housing = home.Housing!;
        double days = (world.Clock.Now - housing.LastWearUpdate).TotalDays;
        if (days <= 0) return;
        int stage = housing.AppearanceStage;
        bool habitable = housing.Habitable;
        housing.Wear = Math.Min(100, housing.Wear + days * 100 / (365.25 * housing.ServiceLifeYears));
        housing.LastWearUpdate = world.Clock.Now;
        if (stage != housing.AppearanceStage || habitable != housing.Habitable) world.City.Revision++;
        if (habitable && !housing.Habitable) world.City.Log(world.Clock.Now, $"Дом {home.Name} требует капитального ремонта. Заселение закрыто.");
    }
}
