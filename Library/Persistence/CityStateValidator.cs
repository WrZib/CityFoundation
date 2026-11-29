using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Textile;
using Library.Transport;

namespace Library.Persistence;

internal static class CityStateValidator
{
    public static void Validate(World world)
    {
        var city = world.City;
        if (city is null || city.Buildings is null || city.Residents is null || city.Households is null ||
            city.Vehicles is null || city.BusLines is null || city.Events is null || city.Demography is null) Fail();
        if (city!.Residents.Count > 20000 || city.Buildings.Count > 10000 || city.Households.Count > 10000 ||
            city.Vehicles.Count > 10000 || city.BusLines.Count > 1000 || city.Events.Count > 100 ||
            city.LastDemographyDate > world.Clock.Now.Date || city.LastHousingWearDate > world.Clock.Now.Date ||
            city.LastHousingWearDate < Library.Simulation.GameClock.Epoch || city.Births < 0 || city.Deaths < 0) Fail();
        var settings = city.Demography;
        if (!Finite(settings.BirthChancePerFamilyPerDay) || settings.BirthChancePerFamilyPerDay > 1 ||
            !Finite(settings.BaseDailyDeathChance) || settings.BaseDailyDeathChance > 1 ||
            settings.PregnancyDays is < 1 or > 3650 || settings.MaximumChildren is < 0 or > 20 ||
            settings.MaximumAgeYears is < 1 or > 120) Fail();
        Unique(city.Buildings.Select(b => b?.Id ?? Guid.Empty));
        Unique(city.Residents.Select(r => r?.Id ?? Guid.Empty));
        Unique(city.Households.Select(h => h?.Id ?? Guid.Empty));
        Unique(city.Vehicles.Select(v => v?.Id ?? Guid.Empty));
        Unique(city.BusLines.Select(l => l?.Id ?? Guid.Empty));
        var buildingIds = city.Buildings.ToDictionary(b => b.Id);
        var people = city.Residents.ToDictionary(r => r.Id);
        var families = city.Households.ToDictionary(h => h.Id);
        var vehicles = city.Vehicles.ToDictionary(v => v.Id);
        var cells = new HashSet<RoadCell>();
        foreach (var building in city.Buildings)
        {
            if (building.Housing != null)
            {
                if (building.Kind != BuildingKind.Home) Fail();
                building.Housing.Validate(world.Clock.Now);
                if (HousingService.Households(world, building.Id) > building.Housing.Apartments ||
                    HousingService.Residents(world, building.Id) > building.Capacity) Fail();
                foreach (var family in city.Households.Where(h => h.HomeId == building.Id))
                {
                    if (family.MemberIds is null || family.ApartmentNumber is null || family.ApartmentNumber < 1 || family.ApartmentNumber > building.Housing.Apartments ||
                        family.MemberIds.Count(id => people.TryGetValue(id, out var resident) && resident.IsAlive) > building.Housing.ResidentsPerApartment) Fail();
                }
                var occupied = city.Households.Where(h => h.HomeId == building.Id && h.MemberIds.Any(id => people.TryGetValue(id, out var person) && person.IsAlive)).ToArray();
                if (occupied.Select(h => h.ApartmentNumber).Distinct().Count() != occupied.Length) Fail();
            }
            if (!Enum.IsDefined(building.Kind) || !Enum.IsDefined(building.RequiredEducation) || !Enum.IsDefined(building.AwardedEducation) ||
                building.Capacity is < 1 or > 100000 || building.StudyDaysRequired is < 1 or > 36500 ||
                !Inside(building.Cell) || !Inside(building.Entrance) || !cells.Add(building.Cell) ||
                world.Roads.Any(r => r.Cell == building.Cell) || string.IsNullOrWhiteSpace(building.Name) || building.Name.Length > 200) Fail();
        }
        foreach (var family in city.Households)
        {
            if (family.MemberIds is null || family.MemberIds.Distinct().Count() != family.MemberIds.Count ||
                family.MemberIds.Any(id => !people.ContainsKey(id) || people[id].HouseholdId != family.Id) ||
                family.MotherId is { } mother && !family.MemberIds.Contains(mother) ||
                family.FatherId is { } father && !family.MemberIds.Contains(father) || family.ChildrenBorn < 0) Fail();
            if (family.HomeId is { } home && buildingIds.TryGetValue(home, out var own) && own.Kind != BuildingKind.Home) Fail();
        }
        foreach (var person in city.Residents)
        {
            if (person.Education is null || person.Schedule is null || person.ParentIds is null ||
                !families.TryGetValue(person.HouseholdId, out var family) || !family.MemberIds.Contains(person.Id) ||
                !Enum.IsDefined(person.Sex) || !Enum.IsDefined(person.Preference) || !Enum.IsDefined(person.Activity) ||
                !Enum.IsDefined(person.Education!.Level) || person.BirthDate > world.Clock.Now ||
                person.Education.StudyDays < 0 || person.ParentIds.Any(id => !people.ContainsKey(id)) ||
                string.IsNullOrWhiteSpace(person.Name) || person.Name.Length > 200 || !Position(person.Position) ||
                !Finite(person.Schedule!.DepartureHour) || person.Schedule.DepartureHour >= 24 ||
                !Finite(person.Schedule.WorkEndHour) || person.Schedule.WorkEndHour > 24 ||
                !Finite(person.Schedule.SchoolEndHour) || person.Schedule.SchoolEndHour > 24) Fail();
            if (person.OwnedVehicleId is { } own && (!vehicles.TryGetValue(own, out var car) ||
                person.IsAlive && car.OwnerResidentId != person.Id)) Fail();
            if (person.CurrentVehicleId is { } current && (!vehicles.TryGetValue(current, out var vehicle) ||
                vehicle.PassengerIds is null || vehicle.OwnerResidentId != person.Id && !vehicle.PassengerIds.Contains(person.Id))) Fail();
            if (person.Employment is { } job && (job.WorkplaceId == Guid.Empty || job.DaysWorked < 0)) Fail();
            ValidateJourney(person.Journey);
        }
        foreach (var vehicle in city.Vehicles)
        {
            if (Math.Abs(vehicle.HeadingX) + Math.Abs(vehicle.HeadingY) != 1) Fail();
            if (!Enum.IsDefined(vehicle.Kind) || !Position(vehicle.Position) || !Finite(vehicle.MaximumSpeedKmH) ||
                vehicle.MaximumSpeedKmH is <= 0 or > 150 || vehicle.Capacity is < 1 or > 200 || vehicle.PassengerIds is null ||
                vehicle.PassengerIds.Count > vehicle.Capacity || vehicle.PassengerIds.Distinct().Count() != vehicle.PassengerIds.Count ||
                vehicle.PassengerIds.Any(id => !people.ContainsKey(id) || !people[id].IsAlive || people[id].CurrentVehicleId != vehicle.Id) ||
                vehicle.OwnerResidentId is { } owner && !people.ContainsKey(owner)) Fail();
            ValidateJourney(vehicle.Journey);
            if (vehicle.Journey is { Route.Count: 0 }) Fail();
        }
        foreach (var line in city.BusLines)
        {
            if (!vehicles.TryGetValue(line.VehicleId, out var bus) || bus.Kind != VehicleKind.Bus || bus.TransitLineId != line.Id ||
                line.StopBuildingIds is null || line.StopBuildingIds.Count > 1000 ||
                line.StopBuildingIds.Distinct().Count() != line.StopBuildingIds.Count || line.NextStopIndex < 0 ||
                !double.IsFinite(line.DwellSecondsRemaining)) Fail();
        }
        foreach (var entry in city.Events)
            if (entry is null || entry.Message is null || entry.Message.Length > 2048) Fail();
        PersonnelValidation.Validate(world, buildingIds);
        TextileValidation.Validate(world, buildingIds);

        bool Inside(RoadCell cell) => cell.X >= 0 && cell.Y >= 0 && cell.X < world.TotalCellWidth / ConstructionGrid.CellSize && cell.Y < world.TotalCellHeight / ConstructionGrid.CellSize;
        bool Position(MapPosition point) => double.IsFinite(point.X) && double.IsFinite(point.Y) && point.X >= 0 && point.Y >= 0 &&
            point.X < world.TotalCellWidth / (double)ConstructionGrid.CellSize && point.Y < world.TotalCellHeight / (double)ConstructionGrid.CellSize;
        void ValidateJourney(Journey? trip)
        {
            if (trip is null) return;
            double cellMeters = world.CellSizeMeters * ConstructionGrid.CellSize;
            if (trip.Route is null || trip.Route.Count > 2000000 || trip.Route.Any(c => !Inside(c)) ||
                trip.SegmentIndex < 0 || trip.SegmentIndex >= Math.Max(1, trip.Route.Count) ||
                !Finite(trip.SegmentProgressMeters) || trip.SegmentProgressMeters >= cellMeters ||
                !Finite(trip.TravelSeconds) || !Finite(trip.DistanceTravelledMeters) ||
                !Enum.IsDefined(trip.Mode) || !Enum.IsDefined(trip.Status) || trip.DestinationBuildingId == Guid.Empty ||
                trip.Route.Count == 0 && trip.Mode != TravelMode.Bus) Fail();
            for (int i = 0; i + 1 < trip.Route!.Count; i++)
                if (Math.Abs(trip.Route[i + 1].X - trip.Route[i].X) + Math.Abs(trip.Route[i + 1].Y - trip.Route[i].Y) != 1) Fail();
        }
    }

    private static bool Finite(double value) => double.IsFinite(value) && value >= 0;
    private static void Unique(IEnumerable<Guid> ids)
    {
        var seen = new HashSet<Guid>();
        foreach (var id in ids) if (id == Guid.Empty || !seen.Add(id)) Fail();
    }
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Fail() => throw new InvalidDataException("Повреждены данные населения, зданий или транспорта.");
}
