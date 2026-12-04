using System;
using Xunit;
using Library.Pedestrian;

namespace Library.Tests;

public class PedestrianTests
{
    [Fact]
    public void SimulateDay_ShouldIncreaseVisitors_AndDecreaseCondition()
    {
        var zone = new PedestrianZone(
            Guid.NewGuid(), 0, 0, PedestrianZoneType.Park, 10
        );
        var random = new Random(42);

        zone.SimulateDay(random);

        Assert.True(zone.DailyVisitors > 0);
        Assert.True(zone.Condition < 100);
    }

    [Fact]
    public void Repair_ShouldRestoreCondition_By25Percent()
    {
        var zone = new PedestrianZone(
            Guid.NewGuid(), 0, 0, PedestrianZoneType.Park, 10
        );
        zone.Condition = 50;

        zone.Repair();

        Assert.Equal(75, zone.Condition);
    }

    [Fact]
    public void Condition_ShouldNotGoBelowZero()
    {
        var zone = new PedestrianZone(
            Guid.NewGuid(), 0, 0, PedestrianZoneType.Park, 10
        );
        zone.Condition = 5;
        var random = new Random(42);

        zone.SimulateDay(random);

        Assert.True(zone.Condition >= 0);
    }

    [Fact]
    public void Network_ShouldCalculateTotalVisitors_Correctly()
    {
        var network = new PedestrianNetwork();
        var z1 = network.AddZone(0, 0, PedestrianZoneType.Park, 10);
        var z2 = network.AddZone(1, 1, PedestrianZoneType.BikePath, 5);

        z1.DailyVisitors = 50;
        z2.DailyVisitors = 30;

        Assert.Equal(80, network.GetTotalDailyVisitors());
    }
}