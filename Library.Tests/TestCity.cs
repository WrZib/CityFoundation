using Library.Models;
using Library.Population;
using Library.Simulation;
using Library.Transport;

namespace Library.Tests;

internal sealed class TestCity
{
    public World World { get; }
    public CityBuilding Home { get; }
    public CityBuilding Work { get; }
    public CityBuilding School { get; }
    public Household Family { get; }
    public Resident Mother => World.City.Residents.Single(r => r.Id == Family.MotherId);
    public Resident Father => World.City.Residents.Single(r => r.Id == Family.FatherId);
    public Resident Child => World.City.Residents.First(r => r.AgeAt(World.Clock.Now) == 9);

    public TestCity(double hour = 7.5)
    {
        World = TestWorld.Create();
        World.Clock = GameClock.Restore((TimeSpan.FromDays(2) + TimeSpan.FromHours(hour)).Ticks, 0, 1, false);
        World.City.LastDemographyDate = World.Clock.Now.Date;
        World.City.Demography.BirthChancePerFamilyPerDay = 0;
        World.City.Demography.BaseDailyDeathChance = 0;
        for (int x = 10; x <= 90; x++) World.Roads.Add(new(new(x, 10), RoadType.Ordinary, RoadDirection.TwoWay));
        World.RebuildRoadNetwork();
        var builder = new CityBuildingService();
        Home = builder.Place(World, new(10, 11), BuildingKind.Home);
        Work = builder.Place(World, new(70, 11), BuildingKind.Workplace); Work.RequiredEducation = EducationLevel.Secondary;
        School = builder.Place(World, new(40, 11), BuildingKind.School);
        Family = new PopulationService().SettleFamily(World, Home.Id);
    }
    public SimulationEngine Engine() => CitySimulation.Create(World);
    public Vehicle Car => World.City.Vehicles.Single(v => v.Id == Father.OwnedVehicleId);
}
