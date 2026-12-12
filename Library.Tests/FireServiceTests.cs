using Library.FireService;
using Library.Personnel;
using Library.Persistence;
using Library.Population;
using Library.Transport;
using System.IO;
using System.Text.Json;
using Xunit;

namespace Library.Tests;

public class FireServiceTests
{
    [Fact]
    public void PlaceCreatesStationStaffVehiclesAndSummary()
    {
        var city = new TestCity();
        var world = city.World;
        var stationType = Enum.GetValues<FireStationType>()[0];
        var profile = FireCatalog.Profile(stationType);

        var station = new FireStationService().Place(world, new(15, 9), stationType);

        Assert.Single(world.City.Fire.Stations);
        Assert.Equal(profile.VehicleCapacity, station.VehicleCapacity);
        Assert.Equal(station.CrewIds.Count, world.City.Fire.Crews.Count);
        Assert.Equal(station.CrewIds.Count, world.City.Vehicles.Count(v => v.Kind == VehicleKind.FireTruck));
        Assert.Single(world.City.Personnel.Sites, s => s.BuildingId == station.BuildingId);

        var summary = Assert.Single(FireStationService.Describe(world, station.BuildingId));
        Assert.True(summary.HasRoad);
        Assert.Equal(station.CrewIds.Count, summary.VehiclesCount);
        Assert.Equal(station.CrewIds.Count, summary.AvailableCrews);
    }

    [Fact]
    public void AddVehicleRespectsGarageCapacity()
    {
        var city = new TestCity();
        var world = city.World;
        var service = new FireStationService();
        var stationType = Enum.GetValues<FireStationType>()[0];
        var vehicleType = Enum.GetValues<FireVehicleType>()[0];
        var station = service.Place(world, new(15, 9), stationType);

        while (station.CrewIds.Count < station.VehicleCapacity)
            service.AddVehicle(world, station.BuildingId, vehicleType);

        Assert.Equal(station.VehicleCapacity, station.CrewIds.Count);
        Assert.Throws<InvalidOperationException>(() => service.AddVehicle(world, station.BuildingId, vehicleType));
    }

    [Fact]
    public void IncidentDispatchesCrewExtinguishesAndReturnsToBase()
    {
        var city = new TestCity();
        var world = city.World;
        world.City.Fire.AutoGenerateIncidents = false;
        var service = new FireStationService();
        var station = service.Place(world, new(15, 9), Enum.GetValues<FireStationType>()[0]);

        var incident = service.ReportIncident(world, city.Home.Id, FireIncidentType.ResidentialFire, FireIncidentSeverity.Low);

        Assert.Equal(FireIncidentStatus.Dispatched, incident.Status);
        Assert.NotEmpty(incident.AssignedCrewIds);
        Assert.Throws<InvalidOperationException>(() =>
            service.ReportIncident(world, city.Home.Id, FireIncidentType.ResidentialFire, FireIncidentSeverity.Low));

        city.Engine().AdvanceGameTime(TimeSpan.FromHours(2));

        Assert.Equal(FireIncidentStatus.Resolved, incident.Status);
        Assert.True(incident.Progress >= incident.RequiredWork);
        Assert.Equal(1, station.Stats.IncidentsResolved);
        Assert.Equal(1, station.Stats.FiresExtinguished);
        Assert.All(world.City.Fire.Crews, c =>
        {
            Assert.Equal(FireCrewStatus.Idle, c.Status);
            Assert.Null(c.CurrentIncidentId);
        });
    }

    [Fact]
    public void DemolitionImpactAndRemovalCleanUpCrewsVehiclesAndTargetIncidents()
    {
        var city = new TestCity();
        var world = city.World;
        world.City.Fire.AutoGenerateIncidents = false;
        var service = new FireStationService();
        var station = service.Place(world, new(15, 9), Enum.GetValues<FireStationType>()[0]);
        var incident = service.ReportIncident(world, city.Home.Id, FireIncidentType.ResidentialFire, FireIncidentSeverity.Low);

        var impact = FireStationService.DemolitionImpact(world, station.BuildingId);
        Assert.NotNull(impact);
        Assert.Contains("расформированы", impact);

        var buildings = new CityBuildingService();
        buildings.Remove(world, station.BuildingId);

        Assert.Empty(world.City.Fire.Stations);
        Assert.Empty(world.City.Fire.Crews);
        Assert.DoesNotContain(world.City.Vehicles, v => v.Kind == VehicleKind.FireTruck);
        Assert.Empty(incident.AssignedCrewIds);
        Assert.Equal(FireIncidentStatus.Reported, incident.Status);

        buildings.Remove(world, city.Home.Id);
        Assert.Equal(FireIncidentStatus.Cancelled, incident.Status);
    }

    [Fact]
    public void SaveAndLoadPreservesFireStateAndRejectsCorruptedData()
    {
        var city = new TestCity();
        var world = city.World;
        world.City.Fire.AutoGenerateIncidents = false;
        var service = new FireStationService();
        service.Place(world, new(15, 9), Enum.GetValues<FireStationType>()[0]);
        var incident = service.ReportIncident(world, city.Home.Id, FireIncidentType.ResidentialFire, FireIncidentSeverity.Medium);
        city.Engine().AdvanceGameTime(TimeSpan.FromMinutes(2));

        string path = Path.Combine(Path.GetTempPath(), $"FireTest-{Guid.NewGuid():N}.sav");
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, path);
            var loaded = saves.Load(path);

            Assert.Equal(JsonSerializer.Serialize(world.City), JsonSerializer.Serialize(loaded.City));
            Assert.Single(loaded.City.Fire.Stations);
            Assert.Single(loaded.City.Fire.Incidents);

            incident.Progress = -5;
            Assert.Throws<InvalidDataException>(() => saves.Save(world, path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void HiringStaffIncreasesEfficiencyAndExtinguishesFaster()
    {
        var unstaffed = new TestCity();
        unstaffed.World.City.Fire.AutoGenerateIncidents = false;
        var fireService = new FireStationService();
        var stationA = fireService.Place(unstaffed.World, new(15, 9), Enum.GetValues<FireStationType>()[0]);
        var incA = fireService.ReportIncident(unstaffed.World, unstaffed.Home.Id, FireIncidentType.ResidentialFire, FireIncidentSeverity.High);

        var staffed = new TestCity();
        staffed.World.City.Fire.AutoGenerateIncidents = false;
        var stationB = fireService.Place(staffed.World, new(15, 9), Enum.GetValues<FireStationType>()[0]);
        var site = staffed.World.City.Personnel.Sites.Single(s => s.BuildingId == stationB.BuildingId);
        var seats = staffed.World.City.Personnel.Positions.Where(p => p.SiteId == site.Id).Take(2).ToArray();
        staffed.Father.Education.Level = EducationLevel.Higher;
        staffed.Mother.Education.Level = EducationLevel.Higher;
        new PersonnelService().Hire(staffed.World, staffed.Father.Id, seats[0].Id);
        if (seats.Length > 1) new PersonnelService().Hire(staffed.World, staffed.Mother.Id, seats[1].Id);
        var incB = fireService.ReportIncident(staffed.World, staffed.Home.Id, FireIncidentType.ResidentialFire, FireIncidentSeverity.High);

        var engineA = unstaffed.Engine();
        var engineB = staffed.Engine();
        var personnelA = new PersonnelService();

        for (int m = 0; m < 15; m++)
        {
            foreach (var worker in unstaffed.World.City.Residents
                .Where(r => r.IsAlive && r.Employment?.WorkplaceId == stationA.BuildingId)
                .ToArray())
            {
                personnelA.Dismiss(unstaffed.World, worker.Id);
            }

            engineA.AdvanceGameTime(TimeSpan.FromMinutes(1));
            engineB.AdvanceGameTime(TimeSpan.FromMinutes(1));
        }

        Assert.True(FireStationService.StaffEfficiency(staffed.World, stationB.BuildingId) >
                    FireStationService.StaffEfficiency(unstaffed.World, stationA.BuildingId));
        Assert.True(incB.Progress > incA.Progress,
            $"staffed={incB.Progress:F2} ({incB.Status}), unstaffed={incA.Progress:F2} ({incA.Status})");
    }
}