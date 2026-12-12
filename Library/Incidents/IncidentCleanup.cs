using Library.Models;

namespace Library.Incidents;

internal static class IncidentCleanup
{
    // После удаления техники убирает её поломку сразу, в том числе если симуляция на паузе.
    internal static void AfterVehicleRemoval(World world)
    {
        var breakdowns = world.City.Incidents.Breakdowns;
        if (breakdowns.Count == 0) return;
        var remaining = world.City.Vehicles.Select(vehicle => vehicle.Id).ToHashSet();
        breakdowns.RemoveAll(item => !remaining.Contains(item.VehicleId));
    }

    // После подтверждения сноса убирает завалы с исчезнувших дорог и снимает перекрытия.
    internal static void AfterRoadRemoval(World world)
    {
        world.City.Incidents.FallenTrees.RemoveAll(tree =>
        {
            if (world.RoadNetwork.Roads.ContainsKey(tree.Road)) return false;
            world.RoadNetwork.SetVehicleClosure(tree.Road, false);
            return true;
        });
    }

    // Убирает из старых сохранений поломки спецтранспорта и завалы на уже снесённых дорогах.
    internal static void AfterLoad(World world)
    {
        var breakdowns = world.City.Incidents.Breakdowns;
        if (breakdowns.Count != 0)
        {
            var supported = world.City.Vehicles.Where(IncidentService.CanBreakVehicle).Select(vehicle => vehicle.Id).ToHashSet();
            breakdowns.RemoveAll(item => !supported.Contains(item.VehicleId));
        }
        AfterRoadRemoval(world);
    }
}
