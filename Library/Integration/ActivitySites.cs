using Library.Models;
using Library.Population;

namespace Library.Integration;

public enum ActivitySiteKind { Home, Work, Education }

/// <summary>Buildings expose their road entrance and capacity without coupling population to a building implementation.</summary>
public sealed record ActivitySite(Guid Id, string Name, ActivitySiteKind Kind, RoadCell Entrance, int Capacity);

public interface IActivitySiteProvider
{
    IEnumerable<ActivitySite> GetSites(World world);
}

public sealed class ActivitySiteRegistry
{
    private readonly List<IActivitySiteProvider> providers = new();
    public void Register(IActivitySiteProvider provider) => providers.Add(provider ?? throw new ArgumentNullException(nameof(provider)));

    public IEnumerable<ActivitySite> GetSites(World world) => world.City.Buildings
        .Where(b => b.Kind is not (BuildingKind.Airport or BuildingKind.Seaport or BuildingKind.BusStop or BuildingKind.TransitControlCenter)).Select(b =>
        new ActivitySite(b.Id, b.Name, b.Kind == BuildingKind.Home ? ActivitySiteKind.Home :
            b.Kind is BuildingKind.Workplace or BuildingKind.FactoryWorkshop or BuildingKind.AutoPlant or BuildingKind.MedicalHospital or BuildingKind.MedicalClinic
                or BuildingKind.Shop or BuildingKind.Cafe or BuildingKind.GasStation
                or BuildingKind.CementPlant or BuildingKind.ConcretePlant or BuildingKind.BrickFactory or BuildingKind.ConstructionCompany
                ? ActivitySiteKind.Work : ActivitySiteKind.Education,
            b.Entrance, b.Capacity))
        .Concat(providers.SelectMany(p => p.GetSites(world))).DistinctBy(s => s.Id);

    public IReadOnlyList<ActivitySite> GetReachableSites(World world, RoadCell from, ActivitySiteKind kind,
        TravelMode mode = TravelMode.Pedestrian)
    {
        // Providers remain authoritative for occupancy; the registry only checks road access and declared capacity.
        return GetSites(world)
            .Where(site => site.Kind == kind && site.Capacity > 0 &&
                world.RoadNetwork.FindShortestRoute(from, site.Entrance, mode).Count > 0)
            .DistinctBy(site => site.Id).ToArray();
    }
}
