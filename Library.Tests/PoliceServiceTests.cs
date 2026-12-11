using Library.Models;
using Library.Persistence;
using Library.Personnel;
using Library.PoliceService;
using Library.Population;
using Library.Transport;
using System.IO;
using System.Text.Json;
using Xunit;

namespace Library.Tests;

public class PoliceServiceTests
{
    [Fact]
    public void PlaceCreatesDepartmentAndCorrectionalFacilityWithStaffAndVehicles()
    {
        var city = new TestCity();
        var world = city.World;
        var service = new PoliceFacilityService();

        var department = service.Place(world, new(15, 9), PoliceFacilityType.PoliceDepartment);
        var prison = service.Place(world, new(20, 9), PoliceFacilityType.CorrectionalFacility);

        Assert.Equal(2, world.City.Police.Facilities.Count);
        Assert.Equal(3, department.UnitIds.Count);
        Assert.Equal(6, department.InmateCapacity);
        Assert.Equal(1, prison.UnitIds.Count);
        Assert.Equal(40, prison.InmateCapacity);
        Assert.Equal(4, world.City.Vehicles.Count(v => v.Kind == VehicleKind.PoliceCar));
        Assert.Equal(2, world.City.Personnel.Sites.Count);

        var prisonSummary = Assert.Single(PoliceFacilityService.Describe(world, prison.BuildingId));
        Assert.True(prisonSummary.HasRoad);
        Assert.Equal("0/40", prisonSummary.InmatesLabel);
    }

    [Fact]
    public void AddVehicleRespectsCapacityLimit()
    {
        var city = new TestCity();
        var world = city.World;
        var service = new PoliceFacilityService();
        var prison = service.Place(world, new(15, 9), PoliceFacilityType.CorrectionalFacility);

        service.AddVehicle(world, prison.BuildingId, PoliceVehicleType.PrisonTransport);
        Assert.Equal(2, prison.UnitIds.Count);
        Assert.Throws<InvalidOperationException>(() =>
            service.AddVehicle(world, prison.BuildingId, PoliceVehicleType.PatrolCar));
    }

    [Fact]
    public void IncidentResolvesAdmitsSuspectsToPrisonAndAutoReleasesAfterSentence()
    {
        var city = new TestCity();
        var world = city.World;
        world.City.Police.AutoGenerateIncidents = false;
        var service = new PoliceFacilityService();

        var department = service.Place(world, new(15, 9), PoliceFacilityType.PoliceDepartment);
        var prison = service.Place(world, new(20, 9), PoliceFacilityType.CorrectionalFacility);

        var incident = service.ReportIncident(world, city.Home.Id, PoliceIncidentType.ArmedThreat, PoliceIncidentSeverity.Medium);

        Assert.Equal(PoliceIncidentStatus.Dispatched, incident.Status);
        Assert.Equal(2, incident.AssignedUnitIds.Count);

        var engine = city.Engine();
        engine.AdvanceGameTime(TimeSpan.FromHours(2));

        Assert.Equal(PoliceIncidentStatus.Resolved, incident.Status);
        Assert.Equal(1, department.Stats.IncidentsResolved);
        Assert.Equal(2, prison.Stats.SuspectsDetained);
        Assert.Equal(2, world.City.Police.Inmates.Count(i => !i.IsReleased && i.FacilityBuildingId == prison.BuildingId));
        Assert.All(world.City.Police.Units, u => Assert.Equal(PoliceUnitStatus.Idle, u.Status));

        // Срок для средней тяжести — 24 часа
        engine.AdvanceGameTime(TimeSpan.FromHours(25));

        Assert.All(world.City.Police.Inmates, i => Assert.True(i.IsReleased));
        Assert.Equal(2, prison.Stats.InmatesReleased);
    }

    [Fact]
    public void EarlyReleaseUpdatesInmateAndFacilityStats()
    {
        var city = new TestCity();
        var world = city.World;
        world.City.Police.AutoGenerateIncidents = false;
        var service = new PoliceFacilityService();
        var department = service.Place(world, new(15, 9), PoliceFacilityType.PoliceDepartment);

        service.ReportIncident(world, city.Home.Id, PoliceIncidentType.Theft, PoliceIncidentSeverity.Low);
        city.Engine().AdvanceGameTime(TimeSpan.FromHours(2));

        var inmate = Assert.Single(world.City.Police.Inmates, i => !i.IsReleased);
        service.ReleaseInmate(world, inmate.Id);

        Assert.True(inmate.IsReleased);
        Assert.Equal(1, department.Stats.InmatesReleased);
    }

    [Fact]
    public void DemolitionImpactReportsInmatesAndRemovalCleansUpEverything()
    {
        var city = new TestCity();
        var world = city.World;
        world.City.Police.AutoGenerateIncidents = false;
        var service = new PoliceFacilityService();
        var department = service.Place(world, new(15, 9), PoliceFacilityType.PoliceDepartment);

        service.ReportIncident(world, city.Home.Id, PoliceIncidentType.Disturbance, PoliceIncidentSeverity.Low);
        city.Engine().AdvanceGameTime(TimeSpan.FromHours(2));

        var impact = PoliceFacilityService.DemolitionImpact(world, department.BuildingId);
        Assert.NotNull(impact);
        Assert.Contains("освобождены", impact);

        new CityBuildingService().Remove(world, department.BuildingId);

        Assert.Empty(world.City.Police.Facilities);
        Assert.Empty(world.City.Police.Units);
        Assert.Empty(world.City.Police.Inmates);
        Assert.DoesNotContain(world.City.Vehicles, v => v.Kind == VehicleKind.PoliceCar);
    }

    [Fact]
    public void SaveAndLoadPreservesPoliceStateAndRejectsCorruptedData()
    {
        var city = new TestCity();
        var world = city.World;
        world.City.Police.AutoGenerateIncidents = false;
        var service = new PoliceFacilityService();
        service.Place(world, new(15, 9), PoliceFacilityType.PoliceDepartment);
        var incident = service.ReportIncident(world, city.Home.Id, PoliceIncidentType.Theft, PoliceIncidentSeverity.Medium);
        city.Engine().AdvanceGameTime(TimeSpan.FromHours(2));

        string path = Path.Combine(Path.GetTempPath(), $"PoliceTest-{Guid.NewGuid():N}.sav");
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, path);
            var loaded = saves.Load(path);

            Assert.Equal(JsonSerializer.Serialize(world.City), JsonSerializer.Serialize(loaded.City));
            Assert.Single(loaded.City.Police.Facilities);
            Assert.Equal(2, loaded.City.Police.Inmates.Count);

            incident.SuspectsCount = -1;
            Assert.Throws<InvalidDataException>(() => saves.Save(world, path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void HiringStaffIncreasesEfficiencyAndResolvesFaster()
    {
        var unstaffed = new TestCity();
        unstaffed.World.City.Police.AutoGenerateIncidents = false;
        var policeService = new PoliceFacilityService();
        var depA = policeService.Place(unstaffed.World, new(15, 9), PoliceFacilityType.PoliceDepartment);
        var incA = policeService.ReportIncident(unstaffed.World, unstaffed.Home.Id, PoliceIncidentType.Theft, PoliceIncidentSeverity.High);

        var staffed = new TestCity();
        staffed.World.City.Police.AutoGenerateIncidents = false;
        var depB = policeService.Place(staffed.World, new(15, 9), PoliceFacilityType.PoliceDepartment);
        var site = staffed.World.City.Personnel.Sites.Single(s => s.BuildingId == depB.BuildingId);
        var seats = staffed.World.City.Personnel.Positions.Where(p => p.SiteId == site.Id).Take(2).ToArray();
        new PersonnelService().Hire(staffed.World, staffed.Father.Id, seats[0].Id);
        new PersonnelService().Hire(staffed.World, staffed.Mother.Id, seats[1].Id);
        var incB = policeService.ReportIncident(staffed.World, staffed.Home.Id, PoliceIncidentType.Theft, PoliceIncidentSeverity.High);

        var engineA = unstaffed.Engine();
        var engineB = staffed.Engine();
        var personnelA = new PersonnelService();

        for (int m = 0; m < 15; m++)
        {
            foreach (var worker in unstaffed.World.City.Residents
                .Where(r => r.IsAlive && r.Employment?.WorkplaceId == depA.BuildingId)
                .ToArray())
            {
                personnelA.Dismiss(unstaffed.World, worker.Id);
            }

            engineA.AdvanceGameTime(TimeSpan.FromMinutes(1));
            engineB.AdvanceGameTime(TimeSpan.FromMinutes(1));
        }

        Assert.True(PoliceFacilityService.StaffEfficiency(staffed.World, depB.BuildingId) >
                    PoliceFacilityService.StaffEfficiency(unstaffed.World, depA.BuildingId));
        Assert.True(incB.CompletedWork > incA.CompletedWork,
            $"staffed={incB.CompletedWork:F2} ({incB.Status}), unstaffed={incA.CompletedWork:F2} ({incA.Status})");
    }
}