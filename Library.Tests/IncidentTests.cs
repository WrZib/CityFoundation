using System.IO;
using Library.Incidents;
using Library.Industry;
using Library.Models;
using Library.Persistence;
using Library.Population;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public sealed class IncidentTests
{
    // Проверяет проход торнадо, однократный урон зданию и сохранение последствий после остановки.
    [Fact]
    public void TornadoMovesAlongRouteDamagesEachHomeOnceAndLeavesGroundAfterStopping()
    {
        var city = new TestCity();
        var world = city.World;
        var home = new CityBuildingService().PlaceHome(world, new(18, 11), HousingType.Detached, 1);
        var placement = new NaturePlacementService(world);
        var affectedTree = placement.PlaceTree(18, 12, TreeModelType.Poplar);
        var outsideTree = placement.PlaceTree(18, 13, TreeModelType.Poplar);
        var tornado = IncidentService.StartTornado(world, [new(10, 11), new(30, 11), new(18, 11), new(32, 11)], 3, 90);
        var engine = city.Engine();
        world.Clock.SetPaused(true);
        engine.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal(MapPosition.Center(new(10, 11)), tornado.Position);

        engine.AdvanceGameTime(TimeSpan.FromSeconds(90));
        double damage = home.Housing!.Wear;
        Assert.InRange(damage, 18, 18.01);
        Assert.Equal(home.Id, Assert.Single(tornado.DamagedBuildings));
        Assert.Contains(new RoadCell(18, 11), world.City.Incidents.BareGround);
        Assert.DoesNotContain(new RoadCell(18, 12), world.City.Incidents.BareGround);
        Assert.InRange(affectedTree.FallDirection!.Value, 0, 7);
        Assert.False(outsideTree.IsFallen);
        Assert.InRange(world.City.Incidents.GeneratedTreeFallDirection(92, 62, world.Seed)!.Value, 0, 7);
        Assert.Null(world.City.Incidents.GeneratedTreeFallDirection(92, 67, world.Seed));
        Assert.Empty(world.City.Incidents.FallenTrees);

        Assert.True(IncidentService.Resolve(world, tornado.Id));
        int scarSize = world.City.Incidents.BareGround.Count;
        engine.AdvanceGameTime(TimeSpan.FromMinutes(1));
        Assert.Equal(scarSize, world.City.Incidents.BareGround.Count);
        Assert.Equal(damage, home.Housing.Wear);
        Assert.True(affectedTree.IsFallen);
        Assert.Empty(world.City.Incidents.Tornadoes);
    }

    // Проверяет, как диаметр и скорость влияют на урон домам разных типов.
    [Theory]
    [InlineData(4, 45, 12)]
    [InlineData(4, 90, 24)]
    [InlineData(8, 45, 24)]
    public void TornadoDamageScalesWithDiameterAndSpeedForAllHousingTypes(int diameter, int speed, double expectedDamage)
    {
        var city = new TestCity();
        var world = city.World;
        var builder = new CityBuildingService();
        var apartment = builder.PlaceHome(world, new(18, 11), HousingType.Apartment, 2);
        var tower = builder.PlaceHome(world, new(20, 11), HousingType.HighRise, 6);
        var tornado = IncidentService.StartTornado(world, [new(14, 11), new(24, 11)], diameter, speed);

        city.Engine().AdvanceGameTime(TimeSpan.FromMinutes(2));

        Assert.Equal(2, tornado.DamagedBuildings.Count);
        Assert.InRange(apartment.Housing!.Wear, expectedDamage, expectedDamage + .01);
        Assert.InRange(tower.Housing!.Wear, expectedDamage, expectedDamage + .01);
    }

    // Проверяет, что завал закрывает дорогу для машин и пропускает пешеходов, а уборка возвращает проезд.
    [Fact]
    public void FallenTreeStopsCarRoutesWhilePedestriansPassAndCleanupReopensRoad()
    {
        var city = new TestCity(8);
        var world = city.World;
        var engine = city.Engine();
        engine.AdvanceGameTime(TimeSpan.FromSeconds(30));
        var tree = new NaturePlacementService(world).PlaceTree(25, 9, TreeModelType.Deciduous);
        var incident = IncidentService.FallTree(world, tree.Id);
        Assert.Equal(TreeModelType.Deciduous, incident.Type);
        Assert.Equal(world.Clock.Now, incident.StartedAt);
        var planner = new RoutePlanner();
        Assert.Empty(world.PlacedTrees);
        Assert.Empty(planner.Find(world, new(10, 10), new(70, 10)).Cells);
        Assert.NotEmpty(planner.Find(world, new(10, 10), new(70, 10), TravelMode.Pedestrian).Cells);
        engine.AdvanceGameTime(TimeSpan.FromMinutes(3));
        Assert.True(city.Car.Position.X < 25.5);
        Assert.Equal(JourneyStatus.Blocked, city.Car.Journey!.Status);

        Assert.True(IncidentService.Resolve(world, incident.Id));
        Assert.NotEmpty(planner.Find(world, new(10, 10), new(70, 10)).Cells);
        engine.AdvanceGameTime(TimeSpan.FromMinutes(3));
        Assert.True(city.Car.Position.X > 25.5);
    }

    // Проверяет, что дерево можно вернуть после освобождения его исходной клетки с сохранением типа и имени.
    [Fact]
    public void FallenTreeReturnsToItsOriginalCellAndReopensTheRoad()
    {
        var world = new TestCity().World;
        var placement = new NaturePlacementService(world);
        var original = placement.PlaceTree(25, 9, TreeModelType.Poplar);
        original.Name = "Старый тополь";
        var incident = IncidentService.FallTree(world, original.Id);

        var replacement = placement.PlaceTree(25, 9, TreeModelType.Spruce);
        Assert.Throws<InvalidOperationException>(() => IncidentService.RestoreFallenTree(world, incident.Id));
        Assert.True(world.RoadNetwork.IsClosedToVehicles(incident.Road));
        Assert.Same(replacement, Assert.Single(world.PlacedTrees));
        Assert.Same(incident, Assert.Single(world.City.Incidents.FallenTrees));

        world.PlacedTrees.Remove(replacement);
        var restored = IncidentService.RestoreFallenTree(world, incident.Id);
        Assert.Equal((original.Id, original.Type, original.Name, original.X, original.Y),
            (restored.Id, restored.Type, restored.Name, restored.X, restored.Y));
        Assert.Empty(world.City.Incidents.FallenTrees);
        Assert.False(world.RoadNetwork.IsClosedToVehicles(incident.Road));
    }

    // Проверяет остановку машины при поломке и продолжение её поездки после ремонта.
    [Fact]
    public void BreakdownFreezesMovingCarAndRepairResumesTheSameJourney()
    {
        var city = new TestCity(8);
        var engine = city.Engine();
        engine.AdvanceGameTime(TimeSpan.FromSeconds(90));
        var vehicle = city.Car;
        var journey = vehicle.Journey;
        Assert.True(vehicle.IsOnRoad);
        var position = vehicle.Position;
        var breakdown = IncidentService.BreakVehicle(city.World, vehicle.Id);
        engine.AdvanceGameTime(TimeSpan.FromMinutes(2));
        Assert.Equal(position, vehicle.Position);
        Assert.Equal(JourneyStatus.Blocked, vehicle.Journey!.Status);
        Assert.Throws<InvalidOperationException>(() => IncidentService.BreakVehicle(city.World, vehicle.Id));
        Assert.True(IncidentService.Resolve(city.World, breakdown.Id));
        engine.AdvanceGameTime(TimeSpan.FromSeconds(60));
        Assert.Same(journey, vehicle.Journey);
        Assert.NotEqual(position, vehicle.Position);
    }

    // Проверяет замедление проезжающих машин возле поломки и возврат скорости за пределами зоны.
    [Fact]
    public void CarsPassBreakdownsAtOneThirdSpeedAndRecoverNormalSpeedOutsideTheRadius()
    {
        var city = new TestCity(8);
        var world = city.World;
        var moving = city.Car;
        var stopped = new Vehicle { Id = world.City.NewId(), Kind = VehicleKind.Car };
        PlaceOnRoad(moving, 28);
        PlaceOnRoad(stopped, 30);
        world.City.Vehicles.Add(stopped);
        IncidentService.BreakVehicle(world, stopped.Id);

        var traffic = new TrafficSystem();
        var tick = TimeSpan.FromSeconds(1);
        double normalDistance = RoutePlanner.EdgeSpeed(world, new(28, 10), new(29, 10), TravelMode.Vehicle,
            moving.MaximumSpeedKmH) / MovementTiming.GameSecondsPerMovementSecond;
        traffic.Update(world, tick);
        Assert.Equal(normalDistance / 3, moving.Journey!.DistanceTravelledMeters, precision: 9);

        double endOfZone = stopped.Position.X + IncidentService.BreakdownRadius;
        for (int step = 0; step < 100 && moving.Position.X <= endOfZone; step++)
            traffic.Update(world, tick);
        Assert.True(moving.Position.X > endOfZone);
        Assert.Equal(JourneyStatus.Moving, moving.Journey.Status);
        Assert.Equal(MapPosition.Center(new(30, 10)), stopped.Position);

        double before = moving.Journey.DistanceTravelledMeters;
        traffic.Update(world, tick);
        Assert.Equal(normalDistance, moving.Journey.DistanceTravelledMeters - before, precision: 9);

        void PlaceOnRoad(Vehicle vehicle, int x)
        {
            vehicle.Position = MapPosition.Center(new(x, 10));
            vehicle.CurrentBuildingId = null;
            vehicle.Journey = new JourneyService().Create(world, null, city.Work.Id, vehicle.Position, TravelMode.Vehicle);
            vehicle.Journey.HasDeparted = true;
        }
    }

    // Проверяет, что дом нельзя заселить, пока он остаётся в зоне хотя бы одной свалки.
    [Fact]
    public void DumpBlocksNewFamiliesOnlyWhileAnyDumpStillCoversTheHome()
    {
        var city = new TestCity();
        var world = city.World;
        var home = new CityBuildingService().PlaceHome(world, new(20, 11), HousingType.Apartment, 2);
        var population = new PopulationService();
        population.SettleFamily(world, home.Id);
        var first = IncidentService.PlaceDump(world, new(20, 13), 2);
        var second = IncidentService.PlaceDump(world, new(21, 12), 2);
        Assert.False(first.Affects(new(22, 11)));
        Assert.Contains("Неприятный запах", Assert.Throws<InvalidOperationException>(() => population.SettleFamily(world, home.Id)).Message);
        Assert.Equal(4, HousingService.Residents(world, home.Id));
        Assert.True(IncidentService.Resolve(world, first.Id));
        Assert.Throws<InvalidOperationException>(() => population.SettleFamily(world, home.Id));
        Assert.True(IncidentService.Resolve(world, second.Id));
        population.SettleFamily(world, home.Id);
        Assert.Equal(8, HousingService.Residents(world, home.Id));
    }

    // Проверяет отдельные действия для каждого дерева, одной клетки следа и всех следов на карте.
    [Fact]
    public void TornadoCleanupActsOnIndividualTreesAndOnlyTheSelectedGroundCell()
    {
        var city = new TestCity();
        var world = city.World;
        var planted = new NaturePlacementService(world).PlaceTree(22, 23, TreeModelType.Poplar);
        IncidentService.StartTornado(world, [new(20, 22), new(24, 22)], 4, 45);
        city.Engine().AdvanceGameTime(TimeSpan.FromMinutes(2));
        var state = world.City.Incidents;
        var plantedTarget = new TornadoTree(new(22, 23), planted.Type, planted.Id);
        Assert.True(TornadoAftermath.ResolveTree(world, plantedTarget, restore: true));
        Assert.False(planted.IsFallen);
        Assert.False(TornadoAftermath.ResolveTree(world, plantedTarget, restore: false));

        var first = new TornadoTree(new(112, 117), TreeModelType.Spruce);
        var second = new TornadoTree(new(113, 117), TreeModelType.Spruce);
        Assert.True(TornadoAftermath.ResolveTree(world, first, restore: true));
        Assert.Null(state.GeneratedTreeFallDirection(112, 117, world.Seed));
        Assert.NotNull(state.GeneratedTreeFallDirection(113, 117, world.Seed));
        Assert.True(TornadoAftermath.ResolveTree(world, second, restore: false));
        Assert.Contains(second.Position, state.RemovedGeneratedTrees);

        Assert.True(TornadoAftermath.RestoreGround(world, new(22, 22)));
        Assert.DoesNotContain(new RoadCell(22, 22), state.BareGround);
        Assert.Contains(new RoadCell(23, 22), state.BareGround);
        Assert.False(TornadoAftermath.RestoreGround(world, new(22, 22)));
        long groundRevision = state.GroundRevision;
        Assert.True(TornadoAftermath.RestoreAllGround(world));
        Assert.Empty(state.BareGround);
        Assert.Equal(groundRevision + 1, state.GroundRevision);
        Assert.False(TornadoAftermath.RestoreAllGround(world));
        Assert.Contains(first.Position, state.RestoredGeneratedTrees);
        Assert.Contains(second.Position, state.RemovedGeneratedTrees);
    }

    // Проверяет общее восстановление без сброса обычного износа или повторного учёта ручного ремонта.
    [Fact]
    public void FullTornadoCleanupRestoresTreesAndGroundAndSubtractsOnlyUnrepairedDamage()
    {
        var city = new TestCity();
        var world = city.World;
        var home = new CityBuildingService().PlaceHome(world, new(18, 11), HousingType.Detached, 1);
        home.Housing!.Wear = 93;
        var complexBuilding = WoodworkingSystem.Place(world, new(20, 11));
        var complex = WoodworkingSystem.Find(world, complexBuilding.Id)!;
        complex.Wear = 30;
        var planted = new NaturePlacementService(world).PlaceTree(22, 12, TreeModelType.Poplar);
        IncidentService.StartTornado(world, [new(14, 11), new(26, 11)], 3, 90);
        Assert.False(TornadoAftermath.RestoreAll(world));
        city.Engine().AdvanceGameTime(TimeSpan.FromMinutes(2));
        var state = world.City.Incidents;
        Assert.Empty(state.Tornadoes);
        Assert.Equal(100, home.Housing.Wear);
        Assert.InRange(state.TornadoWear[home.Id], 6.99, 7);
        Assert.True(planted.IsFallen);
        Assert.NotEmpty(state.BareGround);

        HousingService.Repair(world, home.Id, 4);
        Assert.InRange(state.TornadoWear[home.Id], 2.99, 3);
        var deleted = new TornadoTree(new(112, 62), TreeModelType.Spruce);
        Assert.True(TornadoAftermath.ResolveTree(world, deleted, restore: false));
        Assert.True(TornadoAftermath.RestoreAll(world));

        Assert.InRange(home.Housing.Wear, 93, 93.01);
        Assert.InRange(complex.Wear, 30, 30.01);
        Assert.False(planted.IsFallen);
        Assert.Empty(state.GeneratedTreeFallCells);
        Assert.Contains(deleted.Position, state.RemovedGeneratedTrees);
        Assert.Empty(state.BareGround);
        Assert.Empty(state.TornadoWear);
        Assert.False(TornadoAftermath.RestoreAll(world));
    }

    // Проверяет, что загрузка возвращает инциденты, перекрытие дороги и сохранённые последствия торнадо.
    [Fact]
    public void SaveRestoresAllActiveIncidentsAndRoadClosure()
    {
        var city = new TestCity();
        var world = city.World;
        var tree = new NaturePlacementService(world).PlaceTree(25, 9, TreeModelType.Poplar);
        var closure = IncidentService.FallTree(world, tree.Id);
        var breakdown = IncidentService.BreakVehicle(world, city.Car.Id);
        var dump = IncidentService.PlaceDump(world, new(10, 12), 2);
        var tornadoTree = new NaturePlacementService(world).PlaceTree(22, 23, TreeModelType.Deciduous);
        var tornado = IncidentService.StartTornado(world, [new(20, 22), new(80, 22)], 4, 45);
        city.Engine().AdvanceGameTime(TimeSpan.FromSeconds(20));
        Assert.True(tornadoTree.IsFallen);
        Assert.True(TornadoAftermath.ResolveTree(world, new(new(113, 117), TreeModelType.Spruce), restore: true));
        Assert.True(TornadoAftermath.ResolveTree(world, new(new(114, 117), TreeModelType.Spruce), restore: false));
        string path = Path.Combine(Path.GetTempPath(), $"city-incidents-{Guid.NewGuid():N}.sav");
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, path);
            var loaded = saves.Load(path);
            Assert.True(loaded.RoadNetwork.IsClosedToVehicles(closure.Road));
            Assert.Equal(closure, Assert.Single(loaded.City.Incidents.FallenTrees));
            Assert.Equal(breakdown, Assert.Single(loaded.City.Incidents.Breakdowns));
            Assert.Equal(dump, Assert.Single(loaded.City.Incidents.Dumps));
            var loadedTornado = Assert.Single(loaded.City.Incidents.Tornadoes);
            Assert.Equal(tornado.Position, loadedTornado.Position);
            Assert.Equal(tornado.Route, loadedTornado.Route);
            Assert.True(loaded.City.Incidents.BareGround.SetEquals(world.City.Incidents.BareGround));
            Assert.NotEmpty(loaded.City.Incidents.GeneratedTreeFallCells);
            Assert.True(loaded.City.Incidents.GeneratedTreeFallCells.SetEquals(world.City.Incidents.GeneratedTreeFallCells));
            Assert.Contains(new RoadCell(113, 117), loaded.City.Incidents.RestoredGeneratedTrees);
            Assert.Contains(new RoadCell(114, 117), loaded.City.Incidents.RemovedGeneratedTrees);
            Assert.Equal(world.City.Incidents.GeneratedTreeFallDirection(112, 117, world.Seed),
                loaded.City.Incidents.GeneratedTreeFallDirection(112, 117, loaded.Seed));
            Assert.Equal(tornado.StartedAt, loadedTornado.StartedAt);
            Assert.Equal(tornadoTree.FallDirection, Assert.Single(loaded.PlacedTrees).FallDirection);
            var restoredTree = IncidentService.RestoreFallenTree(loaded, closure.Id);
            Assert.Equal(tree.Id, restoredTree.Id);
            Assert.Equal(tree.Type, restoredTree.Type);
            Assert.False(loaded.RoadNetwork.IsClosedToVehicles(closure.Road));
        }
        finally { File.Delete(path); }
    }
}
