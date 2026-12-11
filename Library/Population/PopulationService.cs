using Library.Models;
using Library.Transport;

namespace Library.Population;

public sealed class PopulationService
{
    public Household SettleFamily(World world, Guid homeId, bool withCar = true)
    {
        var home = CityBuildingService.Find(world, homeId);
        if (home?.Kind != BuildingKind.Home) throw new InvalidOperationException("Выберите жилой дом.");
        if (world.City.Incidents.HasOdor(home.Cell))
            throw new InvalidOperationException("Неприятный запах от свалки. Уберите свалки, влияющие на дом, чтобы заселить семью.");
        if (home.Housing is { } housing)
        {
            if (!housing.Habitable) throw new InvalidOperationException("Дом требует капитального ремонта.");
            if (HousingService.Households(world, home.Id) >= housing.Apartments)
                throw new InvalidOperationException("Все квартиры заняты. Для новой семьи нужна отдельная квартира.");
        }
        int occupied = world.City.Households.Where(h => h.HomeId == homeId)
            .SelectMany(h => h.MemberIds).Count(id => world.City.Residents.Any(r => r.Id == id && r.IsAlive));
        if (occupied + 4 > home.Capacity) throw new InvalidOperationException($"Для семьи нужно четыре свободных места. В «{home.Name}» свободно {Math.Max(0, home.Capacity - occupied)} из {home.Capacity}. Постройте ещё один дом.");
        if (!world.RoadNetwork.Roads.ContainsKey(home.Entrance)) throw new InvalidOperationException("Вход в дом не соединён с дорогой.");
        var city = world.City;
        if (city.Residents.All(r => !r.IsAlive)) city.LastDemographyDate = world.Clock.Now.Date;
        var household = new Household { Id = city.NewId(), HomeId = homeId };
        if (home.Housing != null)
        {
            var occupiedApartments = city.Households.Where(h => h.HomeId == homeId && h.ApartmentNumber != null &&
                h.MemberIds.Any(id => city.Residents.Any(r => r.Id == id && r.IsAlive)))
                .Select(h => h.ApartmentNumber!.Value).ToHashSet();
            household.ApartmentNumber = Enumerable.Range(1, home.Housing.Apartments).First(number => !occupiedApartments.Contains(number));
        }
        city.Households.Add(household);
        int number = city.Households.Count;
        var mother = Add(world, household, $"Анна {number}", Sex.Female, 28, home);
        var father = Add(world, household, $"Иван {number}", Sex.Male, 30, home);
        mother.Education.Level = father.Education.Level = EducationLevel.Secondary;
        mother.PursueHigherEducation = world.City.RandomDouble() < 0.5;
        father.PursueHigherEducation = world.City.RandomDouble() < 0.5;
        household.MotherId = mother.Id; household.FatherId = father.Id;
        var child = Add(world, household, $"Мария {number}", Sex.Female, 9, home);
        var teenager = Add(world, household, $"Алексей {number}", Sex.Male, 16, home);
        teenager.PursueHigherEducation = true;
        child.ParentIds = [mother.Id, father.Id]; teenager.ParentIds = [mother.Id, father.Id];
        household.ChildrenBorn = 2;
        mother.Preference = child.Preference = CommutePreference.Bus;
        if (withCar)
        {
            var car = new Vehicle { Id = city.NewId(), Kind = VehicleKind.Car, OwnerResidentId = father.Id,
                CurrentBuildingId = homeId, Position = father.Position, Capacity = 4, MaximumSpeedKmH = 60 };
            city.Vehicles.Add(car); father.OwnedVehicleId = car.Id; father.Preference = CommutePreference.Car;
        }
        city.Revision++; city.Log(world.Clock.Now, $"В {home.Name} поселилась семья из четырёх человек.");
        return household;
    }

    private static Resident Add(World world, Household household, string name, Sex sex, int age, CityBuilding home)
    {
        var person = new Resident { Id = world.City.NewId(), Name = name, Sex = sex,
            BirthDate = world.Clock.Now.Date.AddYears(-age), HouseholdId = household.Id,
            CurrentBuildingId = home.Id, Position = MapPosition.Center(home.Entrance) };
        world.City.Residents.Add(person); household.MemberIds.Add(person.Id);
        return person;
    }
}
