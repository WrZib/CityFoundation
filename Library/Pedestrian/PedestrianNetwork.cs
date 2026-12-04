using System;
using System.Collections.Generic;
using System.Linq;

namespace Library.Pedestrian;

/// <summary>
/// Менеджер коллекции пешеходных зон города.
/// </summary>
public class PedestrianNetwork
{
    private readonly List<PedestrianZone> _zones = new();
    public IReadOnlyList<PedestrianZone> Zones => _zones.AsReadOnly();

    public PedestrianZone AddZone(int centerX, int centerY, PedestrianZoneType type, int size)
    {
        var zone = new PedestrianZone(Guid.NewGuid(), centerX, centerY, type, size);
        _zones.Add(zone);
        return zone;
    }

    public void RemoveZone(Guid id) => _zones.RemoveAll(z => z.Id == id);

    public PedestrianZone? GetZoneById(Guid id) =>
        _zones.FirstOrDefault(z => z.Id == id);

    public IEnumerable<PedestrianZone> GetZonesNeedingRepair(int threshold = 30) =>
        _zones.Where(z => z.Condition < threshold);

    public int GetTotalDailyVisitors() =>
        _zones.Sum(z => z.DailyVisitors);

    public double GetAverageCondition() =>
        _zones.Count > 0 ? _zones.Average(z => z.Condition) : 0;
}