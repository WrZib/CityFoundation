using Library.Integration;
using Library.Models;
using Xunit;

namespace Library.Tests;

public class IntegrationTests
{
    [Fact]
    public void BuildingProvidersExposeOnlyReachableSitesWithCapacity()
    {
        var world = new World();
        world.Roads.AddRange(Enumerable.Range(0, 3).Select(x => new Road(new(x, 0), RoadType.Ordinary, RoadDirection.TwoWay)));
        world.RebuildRoadNetwork();
        var reachable = new ActivitySite(Guid.NewGuid(), "Работа", ActivitySiteKind.Work, new(2, 0), 5);
        world.ActivitySites.Register(new Provider([reachable,
            new(Guid.NewGuid(), "Далеко", ActivitySiteKind.Work, new(9, 9), 5),
            new(Guid.NewGuid(), "Нет мест", ActivitySiteKind.Work, new(1, 0), 0),
            new(Guid.NewGuid(), "Школа", ActivitySiteKind.Education, new(1, 0), 10)]));
        Assert.Equal(reachable, Assert.Single(world.ActivitySites.GetReachableSites(world, new(0, 0), ActivitySiteKind.Work)));
        world.Roads.RemoveAt(1); world.RebuildRoadNetwork();
        Assert.Empty(world.ActivitySites.GetReachableSites(world, new(0, 0), ActivitySiteKind.Work));
    }

    private sealed class Provider(IEnumerable<ActivitySite> sites) : IActivitySiteProvider
    {
        public IEnumerable<ActivitySite> GetSites(World world) => sites;
    }
}
