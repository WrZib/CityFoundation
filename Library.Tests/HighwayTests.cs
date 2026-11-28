using Library.Construction;
using Library.Generation;
using Library.Models;
using Xunit;

namespace Library.Tests;

public class HighwayTests
{
    [Fact]
    public void HighwaysStayConnectedOnLandSplitByWater()
    {
        var world = TestWorld.Create();
        for (int y = 0; y < 204; y++) TestWorld.SetConstructionCell(world, 100, y, false);
        new HighwayGenerator().Generate(world, 42);
        Assert.NotEmpty(world.Roads);
        var visited = new HashSet<RoadCell>(); var queue = new Queue<RoadCell>(); queue.Enqueue(world.Roads[0].Cell);
        while (queue.TryDequeue(out var cell))
            if (visited.Add(cell)) foreach (var next in world.RoadNetwork.GetNeighbours(cell)) queue.Enqueue(next);
        Assert.Equal(world.Roads.Count, visited.Count);
        var service = new RoadConstructionService(world);
        Assert.All(world.Roads, road => Assert.True(service.IsBuildable(road.Cell)));
        Assert.All(world.Roads, road => Assert.NotEqual(100, road.Cell.X));
        var junction = Assert.Single(world.Roads, r => r.Axis == RoadAxis.Cross);
        Assert.Equal(4, world.RoadNetwork.GetNeighbours(junction.Cell).Count());
    }

    [Fact]
    public void AllWaterWorldProducesNoRoads()
    {
        var world = TestWorld.Create(false); new HighwayGenerator().Generate(world, 42);
        Assert.Empty(world.Roads);
    }

    [Fact]
    public void SameSeedAndTerrainProduceSameRoads()
    {
        var a = TestWorld.Create(); var b = TestWorld.Create(); var generator = new HighwayGenerator();
        generator.Generate(a, 17); generator.Generate(b, 17);
        Assert.Equal(a.Roads.Select(r => (r.Cell, r.Axis)), b.Roads.Select(r => (r.Cell, r.Axis)));
    }
}
