using System.IO;
using System.Text.Json;
using Library.Construction;
using Library.FireService;
using Library.Incidents;
using Library.Models;
using Library.Persistence;
using Library.PoliceService;
using Library.Population;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public sealed class IncidentCleanupTests
{
    // Проверяет запрет поломки для скорой, пожарной и полицейской машины.
    [Theory]
    [InlineData(VehicleKind.Ambulance)]
    [InlineData(VehicleKind.FireTruck)]
    [InlineData(VehicleKind.PoliceCar)]
    public void SpecialVehiclesCannotBeBroken(VehicleKind kind)
    {
        var world = new TestCity().World;
        var vehicle = new Vehicle { Id = world.City.NewId(), Kind = kind };
        world.City.Vehicles.Add(vehicle);
        Assert.Throws<InvalidOperationException>(() => IncidentService.BreakVehicle(world, vehicle.Id));
        Assert.Empty(world.City.Incidents.Breakdowns);
    }

    // Проверяет старые поломки спецмашин при загрузке и сохранение сразу после сноса на паузе.
    [Theory]
    [InlineData(VehicleKind.FireTruck)]
    [InlineData(VehicleKind.PoliceCar)]
    public void DemolishingServiceWithLegacyBreakdownAllowsSavingOnPause(VehicleKind kind)
    {
        var city = new TestCity();
        var world = city.World;
        Guid building = kind == VehicleKind.FireTruck
            ? new FireStationService().Place(world, new(15, 9), Enum.GetValues<FireStationType>()[0]).BuildingId
            : new PoliceFacilityService().Place(world, new(15, 9), PoliceFacilityType.PoliceDepartment).BuildingId;
        var special = world.City.Vehicles.First(vehicle => vehicle.Kind == kind);
        world.City.Incidents.Breakdowns.Add(new(world.City.NewId(), special.Id, world.Clock.Now));
        var privateBreakdown = IncidentService.BreakVehicle(world, city.Car.Id);
        world.Clock.SetPaused(true);
        string path = Path.Combine(Path.GetTempPath(), $"city-incident-cleanup-{Guid.NewGuid():N}.sav");
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, path);
            Assert.Equal(privateBreakdown, Assert.Single(saves.Load(path).City.Incidents.Breakdowns));

            new CityBuildingService().Remove(world, building);
            Assert.Equal(privateBreakdown, Assert.Single(world.City.Incidents.Breakdowns));
            saves.Save(world, path);
            Assert.DoesNotContain(saves.Load(path).City.Vehicles, vehicle => vehicle.Id == special.Id);
        }
        finally { File.Delete(path); }
    }

    // Проверяет, что предпросмотр сноса не убирает дерево, а подтверждение открывает путь для новой дороги.
    [Fact]
    public void RoadDemolitionRemovesClosureOnlyAfterCommit()
    {
        var world = new TestCity().World;
        var tree = new NaturePlacementService(world).PlaceTree(25, 9, TreeModelType.Spruce);
        var fallen = IncidentService.FallTree(world, tree.Id);
        var builder = new RoadConstructionService(world);
        var preview = builder.BeginEdit();
        Assert.True(preview.Preview(new(25, 10), new(26, 10), RoadType.Ordinary, RoadDirection.TwoWay, erase: true).HasChanges);
        preview.Cancel();
        Assert.Equal(fallen, Assert.Single(world.City.Incidents.FallenTrees));
        Assert.True(world.RoadNetwork.IsClosedToVehicles(fallen.Road));

        var demolition = builder.BeginEdit();
        demolition.Preview(new(25, 10), new(26, 10), RoadType.Ordinary, RoadDirection.TwoWay, erase: true);
        demolition.Commit();
        Assert.Empty(world.City.Incidents.FallenTrees);
        Assert.False(world.RoadNetwork.IsClosedToVehicles(fallen.Road));
        world.Roads.Add(new(fallen.Road, RoadType.Ordinary, RoadDirection.TwoWay));
        world.RebuildRoadNetwork();
        Assert.True(world.RoadNetwork.CanTravel(new(24, 10), fallen.Road, TravelMode.Vehicle));
    }

    // Проверяет числовой код древесины в метаданных существующего формата сохранений.
    [Fact]
    public void WoodKeepsItsSavedResourceCode()
    {
        var deposit = JsonSerializer.Deserialize<ResourceDeposit>("""{"Type":8}""");
        Assert.Equal(ResourceType.Wood, deposit!.Type);
        Assert.Equal("8", JsonSerializer.Serialize(ResourceType.Wood));
        Assert.Equal(ResourceType.Coal, JsonSerializer.Deserialize<ResourceType>("7"));
    }
}
