using Library.Models;
using Library.Simulation;

namespace Library.Population;

public sealed class DemographySystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        while (world.City.LastDemographyDate.Date < world.Clock.Now.Date)
        {
            var date = world.City.LastDemographyDate.Date.AddDays(1);
            ProcessDay(world, date);
            world.City.LastDemographyDate = date;
        }
    }

    private static void ProcessDay(World world, DateTime date)
    {
        var city = world.City; var settings = city.Demography;
        foreach (var person in city.Residents.Where(p => p.IsAlive).ToArray())
        {
            int age = person.AgeAt(date);
            double chance = settings.BaseDailyDeathChance * Math.Pow(1 + Math.Max(0, age) / 40.0, 4);
            if (age < settings.MaximumAgeYears && city.RandomDouble() >= chance) continue;
            person.IsAlive = false; person.Activity = ResidentActivity.Deceased;
            person.Employment = null; person.Education.SchoolId = null; person.Journey = null;
            if (person.CurrentVehicleId is { } riding)
                city.Vehicles.FirstOrDefault(v => v.Id == riding)?.PassengerIds.Remove(person.Id);
            person.CurrentVehicleId = null;
            foreach (var car in city.Vehicles.Where(v => v.OwnerResidentId == person.Id))
            { car.Journey = null; car.OwnerResidentId = null; }
            city.Deaths++; city.Revision++; city.Log(date, $"Умер житель {person.Name}, возраст {age}.");
        }

        foreach (var family in city.Households.ToArray())
        {
            var mother = city.Residents.FirstOrDefault(r => r.Id == family.MotherId && r.IsAlive);
            var father = city.Residents.FirstOrDefault(r => r.Id == family.FatherId && r.IsAlive);
            var home = CityBuildingService.Find(world, family.HomeId);
            int occupied = city.Households.Where(h => h.HomeId == family.HomeId).SelectMany(h => h.MemberIds)
                .Count(id => city.Residents.Any(r => r.Id == id && r.IsAlive));
            if (family.ExpectedBirthDate is { } due && date >= due)
            {
                family.ExpectedBirthDate = null;
                if (mother is null || home is null || occupied >= home.Capacity) continue;
                var sex = city.RandomDouble() < .5 ? Sex.Female : Sex.Male;
                var baby = new Resident { Id = city.NewId(), Name = $"{(sex == Sex.Female ? "Елена" : "Михаил")} {city.Births + 1}",
                    Sex = sex, BirthDate = date, HouseholdId = family.Id, Position = MapPosition.Center(home.Entrance),
                    CurrentBuildingId = home.Id, ParentIds = father is null ? [mother.Id] : [mother.Id, father.Id] };
                city.Residents.Add(baby); family.MemberIds.Add(baby.Id);
                family.ChildrenBorn++; city.Births++; city.Revision++;
                city.Log(date, $"Родился ребёнок {baby.Name} в семье {mother.Name}.");
                continue;
            }
            if (family.ExpectedBirthDate != null || mother is null || father is null || home is null ||
                mother.Sex != Sex.Female || father.Sex != Sex.Male || mother.AgeAt(date) is < 18 or > 45 ||
                father.AgeAt(date) is < 18 or > 70 || family.ChildrenBorn >= settings.MaximumChildren || occupied >= home.Capacity) continue;
            if (city.RandomDouble() < settings.BirthChancePerFamilyPerDay)
                family.ExpectedBirthDate = date.AddDays(settings.PregnancyDays);
        }
    }
}
