using Library.Models;
using Library.Population;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public class TransportTests
{
    [Fact]
    public void FastestCarRouteCanBeLongerThanShortestWalkingRoute()
    {
        var world = new World(42, 1, 1);
        for (int x = 1; x <= 7; x++)
        {
            world.Roads.Add(new(new(x, 1), RoadType.Dirt, RoadDirection.TwoWay, RoadAxis.Cross));
            world.Roads.Add(new(new(x, 3), RoadType.Highway, RoadDirection.TwoWay, RoadAxis.Cross));
        }
        world.Roads.Add(new(new(1, 2), RoadType.Highway, RoadDirection.TwoWay, RoadAxis.Cross));
        world.Roads.Add(new(new(7, 2), RoadType.Highway, RoadDirection.TwoWay, RoadAxis.Cross));
        world.Roads[0].Type = world.Roads.Single(r => r.Cell == new RoadCell(7, 1)).Type = RoadType.Highway;
        world.RebuildRoadNetwork(); var planner = new RoutePlanner();
        var car = planner.Find(world, new(1, 1), new(7, 1), TravelMode.Vehicle, 90);
        var foot = planner.Find(world, new(1, 1), new(7, 1), TravelMode.Pedestrian);
        Assert.Equal(11, car.Cells.Count); Assert.Equal(7, foot.Cells.Count);
        Assert.DoesNotContain(new RoadCell(4, 1), car.Cells);
        Assert.True(car.EstimatedSeconds < foot.EstimatedSeconds);
    }

    [Fact]
    public void DeletedRoadStopsCarWithoutTeleportingAndRestoringRoadResumesMovement()
    {
        var city = new TestCity(); city.Car.MaximumSpeedKmH = 1; var engine = city.Engine();
        engine.AdvanceGameTime(TimeSpan.FromSeconds(4));
        var position = city.Car.Position;
        var road = city.World.Roads.Single(r => r.Cell == new RoadCell(40, 10));
        city.World.Roads.Remove(road); city.World.RebuildRoadNetwork();
        engine.AdvanceGameTime(TimeSpan.FromSeconds(5));
        Assert.Equal(JourneyStatus.Blocked, city.Car.Journey!.Status);
        Assert.Equal(position, city.Car.Position);
        city.World.Roads.Add(road); city.World.RebuildRoadNetwork();
        engine.AdvanceGameTime(TimeSpan.FromSeconds(1));
        Assert.True(city.Car.Position.X > position.X);
        Assert.InRange(city.Car.Position.X - position.X, .001, .1);
    }

    [Fact]
    public void DriverWalksHomeInsteadOfDrivingAgainstOneWay()
    {
        var city = new TestCity();
        foreach (var road in city.World.Roads) { road.Direction = RoadDirection.OneWay; road.OneWayFrom = new(road.Cell.X - 1, road.Cell.Y); }
        city.World.RebuildRoadNetwork(); var engine = city.Engine();
        engine.AdvanceGameTime(TimeSpan.FromHours(1));
        Assert.Equal(city.Work.Id, city.Car.CurrentBuildingId);
        engine.AdvanceGameTime(TimeSpan.FromHours(10));
        Assert.Equal(city.Home.Id, city.Father.CurrentBuildingId);
        Assert.Equal(city.Work.Id, city.Car.CurrentBuildingId);
        Assert.Equal(TravelMode.Pedestrian, city.Father.Journey!.Mode);
    }

    [Fact]
    public void CarsQueueRatherThanDepartIntoOccupiedLane()
    {
        var city = new TestCity(); new PopulationService().SettleFamily(city.World, city.Home.Id);
        foreach (var vehicle in city.World.City.Vehicles) vehicle.MaximumSpeedKmH = 5;
        var engine = city.Engine(); engine.AdvanceGameTime(TimeSpan.FromSeconds(2));
        Assert.Single(city.World.City.Vehicles, v => v.IsOnRoad);
        Assert.Contains(city.World.City.Vehicles, v => v.Journey?.Status == JourneyStatus.WaitingForTraffic);
        for (int i = 0; i < 240; i++)
        {
            engine.AdvanceGameTime(TimeSpan.FromSeconds(1));
            var moving = city.World.City.Vehicles.Where(v => v.IsOnRoad).ToArray();
            if (moving.Length == 2) Assert.True(Math.Abs(moving[0].Position.X - moving[1].Position.X) > .8);
        }
    }

    [Fact]
    public void BusBoardsWithinCapacityAndDeliversPassengersBothWays()
    {
        var city = new TestCity();
        var line = TransitSystem.CreateLine(city.World, [city.Home.Id, city.School.Id, city.Work.Id]);
        var bus = city.World.City.Vehicles.Single(v => v.Id == line.VehicleId); bus.Capacity = 1;
        var engine = city.Engine(); engine.AdvanceGameTime(TimeSpan.FromSeconds(5));
        Assert.Single(bus.PassengerIds);
        Assert.Contains(city.World.City.Residents, r => r.Activity == ResidentActivity.WaitingForBus);
        engine.AdvanceGameTime(TimeSpan.FromHours(1));
        Assert.Equal(city.Work.Id, city.Mother.CurrentBuildingId);
        Assert.Equal(city.School.Id, city.Child.CurrentBuildingId);
        Assert.Equal(TravelMode.Bus, city.Mother.Journey!.Mode);
        engine.AdvanceGameTime(TimeSpan.FromHours(9));
        Assert.Equal(city.Home.Id, city.Mother.CurrentBuildingId);
        Assert.Equal(TravelMode.Bus, city.Mother.Journey!.Mode);
        Assert.True(bus.PassengerIds.Count <= bus.Capacity);
    }

    [Fact]
    public void CircularBusLineRejectsUnreachableReturnLeg()
    {
        var city = new TestCity();
        foreach (var road in city.World.Roads) { road.Direction = RoadDirection.OneWay; road.OneWayFrom = new(road.Cell.X - 1, road.Cell.Y); }
        city.World.RebuildRoadNetwork();
        Assert.Throws<InvalidOperationException>(() => TransitSystem.CreateLine(city.World, [city.Home.Id, city.Work.Id]));
        Assert.Empty(city.World.City.BusLines);
    }

    [Fact]
    public void NewDetourReplansExistingJourneyWithoutResettingPartialProgress()
    {
        var city = new TestCity(); city.Car.MaximumSpeedKmH = 1;
        var engine = city.Engine(); engine.AdvanceGameTime(TimeSpan.FromSeconds(4));
        var position = city.Car.Position;
        city.World.Roads.RemoveAll(r => r.Cell == new RoadCell(40, 10));
        foreach (int x in new[] { 39, 41 }) city.World.Roads.Single(r => r.Cell == new RoadCell(x, 10)).Axis = RoadAxis.Cross;
        foreach (var cell in new[] { new RoadCell(39, 11), new(39, 12), new(40, 12), new(41, 12), new(41, 11) })
            city.World.Roads.Add(new(cell, RoadType.Ordinary, RoadDirection.TwoWay, RoadAxis.Cross));
        city.World.RebuildRoadNetwork(); engine.AdvanceGameTime(TimeSpan.FromSeconds(1));
        Assert.NotEqual(JourneyStatus.Blocked, city.Car.Journey!.Status);
        Assert.Contains(new RoadCell(40, 12), city.Car.Journey.Route);
        Assert.DoesNotContain(new RoadCell(40, 10), city.Car.Journey.Route);
        Assert.InRange(city.Car.Position.X - position.X, .001, .1);
    }

    [Fact]
    public void VehiclesWaitForAnOccupiedIntersection()
    {
        var city = new TestCity(); city.Car.MaximumSpeedKmH = 1;
        var engine = city.Engine(); engine.AdvanceGameTime(TimeSpan.FromSeconds(1));
        var junction = city.World.Roads.Single(r => r.Cell == new RoadCell(11, 10)); junction.Axis = RoadAxis.Cross;
        var stopped = new Vehicle { Id = Guid.NewGuid(), Kind = VehicleKind.Car, Position = new(11.5, 10.5), MaximumSpeedKmH = 1,
            Journey = new Journey { DestinationBuildingId = Guid.NewGuid(), Route = [new(11, 10), new(12, 10)], HasDeparted = true } };
        city.World.City.Vehicles.Add(stopped); city.World.RebuildRoadNetwork();
        var before = city.Car.Position; engine.AdvanceGameTime(TimeSpan.FromSeconds(2));
        Assert.Equal(before, city.Car.Position);
        Assert.Equal(JourneyStatus.WaitingForTraffic, city.Car.Journey!.Status);
    }

    [Fact]
    public void MissingBusStopDoesNotTrapPassengersOrCrashTheSimulation()
    {
        var city = new TestCity(); var line = TransitSystem.CreateLine(city.World, [city.Home.Id, city.School.Id, city.Work.Id]);
        var engine = city.Engine(); engine.AdvanceGameTime(TimeSpan.FromSeconds(5));
        new CityBuildingService().Remove(city.World, city.Work.Id);
        engine.AdvanceGameTime(TimeSpan.FromMinutes(20));
        Assert.DoesNotContain(city.Work.Id, line.StopBuildingIds);
        Assert.Null(city.Mother.Employment);
        Assert.All(city.World.City.Vehicles, v => Assert.True(v.PassengerIds.Count <= v.Capacity));
    }
}
