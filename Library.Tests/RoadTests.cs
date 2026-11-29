using Library.Models;
using Library.Construction;
using Xunit;

namespace Library.Tests;

public class RoadTests
{
    private static Road Road(int x, int y, RoadAxis axis = RoadAxis.Horizontal) =>
        new(new(x, y), RoadType.Ordinary, RoadDirection.TwoWay, axis);

    [Fact]
    public void MissingEndpointsNeverProduceRoute()
    {
        var net = new RoadNetwork(); net.Rebuild([Road(0, 0)]);
        Assert.Empty(net.FindShortestRoute(new(-1, 0), new(0, 0)));
        Assert.Empty(net.FindShortestRoute(new(0, 0), new(1, 0)));
        Assert.Empty(net.FindShortestRoute(new(9, 9), new(9, 9)));
        Assert.Single(net.FindShortestRoute(new(0, 0), new(0, 0)));
        Assert.Empty(net.GetNeighbours(new(-1, 0)));
    }

    [Theory]
    [InlineData(1, 0)] [InlineData(-1, 0)] [InlineData(0, 1)] [InlineData(0, -1)]
    public void OneWayAllowsOnlyForwardEntryAndExit(int dx, int dy)
    {
        var axis = dx != 0 ? RoadAxis.Horizontal : RoadAxis.Vertical;
        var oneWay = Road(0, 0, axis);
        oneWay.Direction = RoadDirection.OneWay; oneWay.OneWayFrom = new(-dx, -dy);
        var net = new RoadNetwork();
        net.Rebuild([Road(-dx, -dy, axis), oneWay, Road(dx, dy, axis), Road(-dy, dx, RoadAxis.Cross)]);
        Assert.True(net.CanTravel(new(-dx, -dy), new(0, 0)));
        Assert.True(net.CanTravel(new(0, 0), new(dx, dy)));
        Assert.False(net.CanTravel(new(0, 0), new(-dx, -dy)));
        Assert.False(net.CanTravel(new(dx, dy), new(0, 0)));
        Assert.False(net.CanTravel(new(0, 0), new(-dy, dx)));
        Assert.True(net.CanTravel(new(0, 0), new(-dx, -dy), TravelMode.Pedestrian));
    }

    [Fact]
    public void InvalidOneWayFailsClosed()
    {
        var road = Road(0, 0); road.Direction = RoadDirection.OneWay;
        var net = new RoadNetwork(); net.Rebuild([road, Road(1, 0)]);
        Assert.Empty(net.FindShortestRoute(new(0, 0), new(1, 0)));
    }

    [Fact]
    public void AxesDoNotConnectUntilIntersectionIsExplicit()
    {
        var a = Road(0, 0); var b = Road(0, 1, RoadAxis.Vertical);
        var net = new RoadNetwork(); net.Rebuild([a, b]);
        Assert.False(net.IsConnected(a.Cell, b.Cell));
        a.Axis = RoadAxis.Cross;
        Assert.True(net.IsConnected(a.Cell, b.Cell));
        Assert.Equal(2, net.FindShortestRoute(a.Cell, b.Cell).Count);
    }

    [Fact]
    public void DisconnectedAndDiagonalRoadsAreUnreachable()
    {
        var net = new RoadNetwork(); net.Rebuild([Road(0, 0), Road(1, 1), Road(3, 0)]);
        Assert.Empty(net.FindShortestRoute(new(0, 0), new(1, 1)));
        Assert.Empty(net.FindShortestRoute(new(0, 0), new(3, 0)));
    }

    [Fact]
    public void RouteCanTurnAtCrossAndDisappearsAfterDemolition()
    {
        var world = TestWorld.Create();
        var service = new RoadConstructionService(world);
        var edit = service.BeginEdit(); edit.Preview(new(10, 10), new(16, 10), RoadType.Ordinary, RoadDirection.TwoWay); edit.Commit();
        edit = service.BeginEdit(); edit.Preview(new(13, 10), new(13, 16), RoadType.Dirt, RoadDirection.TwoWay); edit.Commit();
        var route = world.RoadNetwork.FindShortestRoute(new(10, 10), new(13, 16));
        Assert.Equal(10, route.Count);
        Assert.Equal(RoadAxis.Cross, world.RoadNetwork.Roads[new(13, 10)].Axis);
        edit = service.BeginEdit(); edit.Preview(new(13, 10), new(13, 10), RoadType.Dirt, RoadDirection.TwoWay, true); edit.Commit();
        Assert.Empty(world.RoadNetwork.FindShortestRoute(new(10, 10), new(13, 16)));
    }

    [Fact]
    public void WholeFootprintMustBeBuildableAndStrokeStopsAtObstacle()
    {
        var world = TestWorld.Create();
        TestWorld.SetCell(world, 16, 10, new(0, TerrainType.Water));
        var service = new RoadConstructionService(world);
        Assert.False(service.IsBuildable(new(3, 2)));
        var edit = service.BeginEdit(); edit.Preview(new(1, 2), new(6, 2), RoadType.Dirt, RoadDirection.TwoWay); edit.Commit();
        Assert.Equal(new[] { new RoadCell(1, 2), new RoadCell(2, 2) }, world.Roads.Select(r => r.Cell));
        Assert.False(service.IsBuildable(new(-1, 0)));
        Assert.False(service.IsBuildable(new(204, 0))); // Incomplete edge footprint.
    }

    [Fact]
    public void ChangingPreviewRestoresOriginalRoadTypeAndDirection()
    {
        var world = TestWorld.Create(); world.Roads.Add(Road(10, 10)); world.RebuildRoadNetwork();
        var edit = new RoadConstructionService(world).BeginEdit();
        edit.Preview(new(10, 10), new(14, 10), RoadType.Dirt, RoadDirection.OneWay);
        edit.Preview(new(10, 10), new(10, 14), RoadType.Dirt, RoadDirection.TwoWay);
        Assert.DoesNotContain(world.Roads, r => r.Cell == new RoadCell(14, 10));
        edit.Cancel();
        var original = Assert.Single(world.Roads);
        Assert.Equal(RoadType.Ordinary, original.Type);
        Assert.Equal(RoadAxis.Horizontal, original.Axis);
        Assert.Equal(RoadDirection.TwoWay, original.Direction);
        Assert.Throws<InvalidOperationException>(() => edit.Preview(new(0, 0), new(1, 0), RoadType.Dirt, RoadDirection.TwoWay));
    }

    [Fact]
    public void DragDirectionDefinesOneWayAndIntersectionsRemainTwoWay()
    {
        var world = TestWorld.Create(); var service = new RoadConstructionService(world);
        var edit = service.BeginEdit(); edit.Preview(new(16, 10), new(10, 10), RoadType.Dirt, RoadDirection.OneWay); edit.Commit();
        Assert.Equal(7, world.RoadNetwork.FindShortestRoute(new(16, 10), new(10, 10)).Count);
        Assert.Empty(world.RoadNetwork.FindShortestRoute(new(10, 10), new(16, 10)));
        edit = service.BeginEdit(); edit.Preview(new(13, 10), new(13, 14), RoadType.Ordinary, RoadDirection.OneWay); edit.Commit();
        Assert.Equal(RoadDirection.TwoWay, world.RoadNetwork.Roads[new(13, 10)].Direction);
        Assert.Equal(8, world.RoadNetwork.FindShortestRoute(new(16, 10), new(13, 14)).Count);
    }

    [Fact]
    public void DuplicateRoadsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new RoadNetwork().Rebuild([Road(0, 0), Road(0, 0)]));
    }
}
