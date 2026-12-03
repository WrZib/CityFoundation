using Library.Models;
using Library.Population;
using Library.Simulation;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public class GroundTransitTests
{
    [Fact]
    public void ScheduledLineStoresOrderedStopsDwellAndCreatesBus()
    {
        var city = new TestCity();
        var first = Stop(city, 12);
        var middle = Stop(city, 13);
        var last = Stop(city, 14);

        var line = TransitService.CreateScheduledLine(city.World, "Центр", [(first.Id, 0), (middle.Id, 3), (last.Id, 1)], TimeSpan.FromHours(8));

        Assert.Equal("Центр", line.Name);
        Assert.Equal(new[] { first.Id, middle.Id, last.Id }, line.StopBuildingIds);
        Assert.Equal(new[] { 0, 3, 1 }, line.StopDwellMinutes);
        Assert.True(line.UsesDailySchedule);
        Assert.Equal(city.World.Clock.Now.Date.AddHours(8), line.NextDepartureAt);
        var bus = Assert.Single(city.World.City.Vehicles, v => v.Id == line.VehicleId);
        Assert.Equal(VehicleKind.Bus, bus.Kind);
        Assert.Equal(TransitService.BusCapacity, bus.Capacity);
        Assert.Equal(first.Id, bus.CurrentBuildingId);
    }

    [Fact]
    public void ScheduledLineRejectsRoadThatCannotBeUsedInBothDirections()
    {
        var city = new TestCity();
        var first = Stop(city, 12);
        var second = Stop(city, 14);
        foreach (var road in city.World.Roads)
        { road.Direction = RoadDirection.OneWay; road.OneWayFrom = new(road.Cell.X - 1, road.Cell.Y); }
        city.World.RebuildRoadNetwork();

        var error = Assert.Throws<InvalidOperationException>(() => TransitService.CreateScheduledLine(
            city.World, "Односторонний", [(first.Id, 0), (second.Id, 0)], TimeSpan.FromHours(8)));

        Assert.Contains("в обоих направлениях", error.Message);
        Assert.DoesNotContain(city.World.City.BusLines, l => l.UsesDailySchedule);
    }

    [Fact]
    public void BusWaitsAtIntermediateStopThenReturnsOnNextDay()
    {
        var city = new TestCity();
        var first = Stop(city, 12);
        var middle = Stop(city, 13);
        var last = Stop(city, 14);
        var line = TransitService.CreateScheduledLine(city.World, "Петля", [(first.Id, 0), (middle.Id, 2), (last.Id, 0)], TimeSpan.FromHours(8));
        var bus = city.World.City.Vehicles.Single(v => v.Id == line.VehicleId);
        var engine = city.Engine();

        StartAndReachNextStop(city, engine, line, bus, first, middle);
        Assert.Equal(middle.Id, bus.CurrentBuildingId);
        Assert.InRange(line.DwellSecondsRemaining, 115, 120);
        engine.AdvanceGameTime(TimeSpan.FromSeconds(60));
        Assert.Null(bus.Journey);
        Assert.InRange(line.DwellSecondsRemaining, 50, 60);
        engine.AdvanceGameTime(TimeSpan.FromSeconds(65));
        Assert.Equal(last.Id, bus.CurrentBuildingId);
        Assert.Equal(-1, line.Direction);
        var nextDayDeparture = city.World.Clock.Now.Date.AddDays(1).AddHours(8);
        Assert.Equal(nextDayDeparture, line.NextDepartureAt);
        Assert.Null(bus.Journey);

        city.World.Clock = GameClock.Restore((nextDayDeparture - GameClock.Epoch).Ticks, 0, 1, false);
        engine.AdvanceGameTime(TimeSpan.FromSeconds(1));
        Assert.Equal(middle.Id, bus.Journey?.DestinationBuildingId);
    }

    [Fact]
    public void PassengerBoardsAndLeavesAtBookedStops()
    {
        var city = new TestCity();
        var boarding = new CityBuildingService().Place(city.World, new(10, 9), BuildingKind.BusStop);
        var destination = Stop(city, 12);
        var line = TransitService.CreateScheduledLine(city.World, "Дом—центр", [(boarding.Id, 0), (destination.Id, 0)], TimeSpan.FromHours(8));
        var resident = city.Mother;
        resident.Employment = null; resident.Education.SchoolId = null; resident.Schedule.DepartureHour = 23;
        var departure = line.NextDepartureAt!.Value;

        var booking = TransitService.SchedulePassenger(city.World, line.Id, resident.Id, boarding.Id, destination.Id, departure);
        Assert.True(booking.WalkStartsAt > city.World.Clock.Now);
        Assert.Null(resident.CurrentBusBookingId);

        var bus = city.World.City.Vehicles.Single(v => v.Id == line.VehicleId);
        var route = new RoutePlanner().Find(city.World, boarding.Entrance, destination.Entrance, TravelMode.Bus, bus.MaximumSpeedKmH);
        var engine = city.Engine();
        var endAt = departure.AddSeconds(Math.Ceiling(route.EstimatedSeconds) + 10);
        while (booking.Status != BusBookingStatus.Arrived && city.World.Clock.Now < endAt)
            engine.AdvanceGameTime(TimeSpan.FromSeconds(1));

        Assert.Equal(BusBookingStatus.Arrived, booking.Status);
        Assert.Null(resident.CurrentBusBookingId);
        Assert.Null(resident.CurrentVehicleId);
        Assert.Equal(destination.Id, resident.CurrentBuildingId);
        Assert.DoesNotContain(resident.Id, bus.PassengerIds);
    }

    [Fact]
    public void PassengerCannotBookStopWithoutPedestrianConnectionFromHome()
    {
        var city = new TestCity();
        for (int x = 100; x <= 120; x++) city.World.Roads.Add(new(new(x, 10), RoadType.Ordinary, RoadDirection.TwoWay));
        city.World.RebuildRoadNetwork();
        var first = Stop(city, 105);
        var second = Stop(city, 110);
        var line = TransitService.CreateScheduledLine(city.World, "Изолированный", [(first.Id, 0), (second.Id, 0)], TimeSpan.FromHours(8));

        var error = Assert.Throws<InvalidOperationException>(() => TransitService.SchedulePassenger(city.World, line.Id,
            city.Mother.Id, first.Id, second.Id, city.World.Clock.Now.AddHours(2)));

        Assert.Contains("Житель не может дойти от дома", error.Message);
        Assert.Empty(city.World.City.BusBookings);
    }

    private static CityBuilding Stop(TestCity city, int x) =>
        new CityBuildingService().Place(city.World, new(x, 11), BuildingKind.BusStop);

    private static void StartAndReachNextStop(TestCity city, SimulationEngine engine, BusLine line, Vehicle bus,
        CityBuilding from, CityBuilding to)
    {
        if (bus.Journey is null)
        {
            var departure = line.NextDepartureAt ?? throw new InvalidOperationException("Маршрут не запланировал отправление.");
            city.World.Clock = GameClock.Restore((departure - GameClock.Epoch - TimeSpan.FromSeconds(1)).Ticks, 0, 1, false);
            engine.AdvanceGameTime(TimeSpan.FromSeconds(1));
        }
        Assert.Equal(to.Id, bus.Journey?.DestinationBuildingId);
        var route = new RoutePlanner().Find(city.World, from.Entrance, to.Entrance, TravelMode.Bus, bus.MaximumSpeedKmH);
        engine.AdvanceGameTime(TimeSpan.FromSeconds(Math.Ceiling(route.EstimatedSeconds) + 3));
    }
}
