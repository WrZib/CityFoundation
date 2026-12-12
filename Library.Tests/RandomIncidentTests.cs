using System.IO;
using Library.Incidents;
using Library.Models;
using Library.Persistence;
using Library.Population;
using Library.Simulation;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public sealed class RandomIncidentTests
{
    // Проверяет выключенный старт, отдельные галочки и единственную проверку за игровой день.
    [Fact]
    public void RandomEventsRespectGlobalAndIndividualSettings()
    {
        var city = new TestCity();
        var world = city.World;
        var incidents = world.City.Incidents;
        var settings = incidents.RandomEvents;
        Assert.False(settings.Enabled);
        Assert.All(new[] { settings.Tornado, settings.FallenTree, settings.Breakdown, settings.Dump },
            rule => Assert.True(rule.Enabled));
        settings.Tornado.Chance = settings.FallenTree.Chance = settings.Breakdown.Chance = settings.Dump.Chance = 100;
        var system = new IncidentSystem();
        system.Update(world, TimeSpan.FromSeconds(1));
        Assert.Empty(incidents.Tornadoes);

        settings.Enabled = true;
        settings.Breakdown.Enabled = false;
        settings.Dump.Chance = 0;
        long date = world.Clock.ElapsedTicks / TimeSpan.TicksPerDay * TimeSpan.TicksPerDay;
        world.Clock = GameClock.Restore(date, 0, 1, false);
        system.Update(world, TimeSpan.FromSeconds(1));
        int minute = Assert.IsType<int>(settings.Tornado.ScheduledMinute);
        Assert.InRange(minute, 1, 1439);
        Assert.Empty(incidents.Tornadoes);
        world.Clock = GameClock.Restore(date + (minute - 1) * TimeSpan.TicksPerMinute, 0, 1, false);
        system.Update(world, TimeSpan.FromSeconds(1));
        Assert.Empty(incidents.Tornadoes);
        world.Clock = GameClock.Restore(date + minute * TimeSpan.TicksPerMinute, 0, 1, false);
        system.Update(world, TimeSpan.FromSeconds(1));
        Assert.Equal(world.Clock.Now, Assert.Single(incidents.Tornadoes).StartedAt);
        Assert.Empty(incidents.FallenTrees);
        Assert.Empty(incidents.Breakdowns);
        Assert.Empty(incidents.Dumps);
    }

    // Проверяет случайное размещение всех четырёх событий и сохранение настроек города.
    [Fact]
    public void GuaranteedEventsUseValidTargetsAndPersistSettings()
    {
        var city = new TestCity(8);
        var world = city.World;
        city.Engine().AdvanceGameTime(TimeSpan.FromSeconds(90));
        Assert.True(city.Car.IsOnRoad);
        var tree = new NaturePlacementService(world).PlaceTree(25, 9, TreeModelType.Spruce);
        var state = world.City.Incidents;
        var settings = state.RandomEvents;
        settings.Enabled = true;
        settings.Tornado.Chance = settings.FallenTree.Chance = settings.Breakdown.Chance = settings.Dump.Chance = 100;
        var system = new IncidentSystem();
        system.Update(world, TimeSpan.FromSeconds(1));
        long date = world.Clock.ElapsedTicks / TimeSpan.TicksPerDay * TimeSpan.TicksPerDay;
        world.Clock = GameClock.Restore(date + 1439 * TimeSpan.TicksPerMinute, 0, 1, false);
        system.Update(world, TimeSpan.FromSeconds(1));
        var tornado = Assert.Single(state.Tornadoes);
        var grid = new ConstructionGrid(world);
        Assert.All(tornado.Route, cell =>
        {
            Assert.InRange(cell.X, 0, world.TotalCellWidth / ConstructionGrid.CellSize - 1);
            Assert.InRange(cell.Y, 0, world.TotalCellHeight / ConstructionGrid.CellSize - 1);
        });
        Assert.NotEqual(tornado.Route[0], tornado.Route[^1]);
        Assert.InRange(tornado.Diameter, 2, 8);
        Assert.InRange(tornado.SpeedKmH, 25, 100);
        var fallen = Assert.Single(state.FallenTrees);
        Assert.Equal(tree.Id, fallen.OriginalTreeId);
        Assert.True(world.RoadNetwork.IsClosedToVehicles(fallen.Road));
        Assert.Contains(world.City.Vehicles, vehicle => vehicle.Id == Assert.Single(state.Breakdowns).VehicleId);
        var dump = Assert.Single(state.Dumps);
        var (x, y) = grid.GetWorldPosition(dump.Cell.X, dump.Cell.Y);
        Assert.True(grid.IsInsideWorld(x, y));
        Assert.DoesNotContain(world.City.Buildings, building => building.Cell == dump.Cell);
        Assert.Contains(world.City.Buildings, building =>
            Math.Pow(dump.Cell.X - building.Cell.X, 2) + Math.Pow(dump.Cell.Y - building.Cell.Y, 2) <= 144);

        settings.Dump.Enabled = false;
        settings.Breakdown.Chance = 27;
        string path = Path.Combine(Path.GetTempPath(), $"city-random-events-{Guid.NewGuid():N}.sav");
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, path);
            var loaded = saves.Load(path).City.Incidents.RandomEvents;
            Assert.True(loaded.Enabled);
            Assert.False(loaded.Dump.Enabled);
            Assert.Equal(27, loaded.Breakdown.Chance);
            Assert.Equal(settings.LastCheckedDay, loaded.LastCheckedDay);
        }
        finally { File.Delete(path); }
    }

    // Проверяет, что ночная поломка дожидается выезда и пропускает припаркованный транспорт.
    [Fact]
    public void ScheduledBreakdownWaitsForVehicleOnRoad()
    {
        var city = new TestCity();
        var world = city.World;
        var state = world.City.Incidents;
        var rule = state.RandomEvents.Breakdown;
        long day = world.Clock.ElapsedTicks / TimeSpan.TicksPerDay;
        long date = day * TimeSpan.TicksPerDay;
        state.RandomEvents.Enabled = true;
        state.RandomEvents.LastCheckedDay = day;
        rule.ScheduledMinute = 60;
        world.Clock = GameClock.Restore(date + TimeSpan.FromHours(1).Ticks, 0, 1, false);
        var system = new IncidentSystem();
        system.Update(world, TimeSpan.FromSeconds(1));
        Assert.Empty(state.Breakdowns);
        Assert.Equal(60, rule.ScheduledMinute);
        Assert.False(city.Car.IsOnRoad);

        var ambulance = new Vehicle { Id = world.City.NewId(), Kind = VehicleKind.Ambulance, Position = MapPosition.Center(new(15, 10)) };
        ambulance.Journey = new JourneyService().Create(world, null, city.Work.Id, ambulance.Position, TravelMode.Vehicle);
        ambulance.Journey.HasDeparted = true;
        world.City.Vehicles.Add(ambulance);
        system.Update(world, TimeSpan.FromSeconds(1));
        Assert.Empty(state.Breakdowns);

        var active = new Vehicle { Id = world.City.NewId(), Position = MapPosition.Center(new(16, 10)) };
        active.Journey = new JourneyService().Create(world, null, city.Work.Id, active.Position, TravelMode.Vehicle);
        active.Journey.HasDeparted = true;
        world.City.Vehicles.Add(active);
        world.Clock = GameClock.Restore(date + TimeSpan.FromHours(8).Ticks, 0, 1, false);
        system.Update(world, TimeSpan.FromSeconds(1));
        Assert.Equal(active.Id, Assert.Single(state.Breakdowns).VehicleId);
        Assert.Null(rule.ScheduledMinute);
    }
}
