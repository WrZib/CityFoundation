using System.IO;
using System.Text.Json;
using Library.FireService;
using Library.Models;
using Library.Persistence;
using Library.Population;
using Library.Transport;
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
}