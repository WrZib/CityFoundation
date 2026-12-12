using Library.Industry;
using Library.Models;
using Library.Population;

namespace Library.Incidents;

// Generated trees use terrain coordinates. Planted trees are addressed by their existing identifier.
public readonly record struct TornadoTree(RoadCell Position, TreeModelType Type, Guid? PlantedId = null);

public static class TornadoAftermath
{
    // Отдельно записывает прирост износа от торнадо с учётом уже накопленного износа и предела в 100 процентов.
    internal static void ApplyBuildingDamage(World world, CityBuilding building, WoodworkingComplex? complex, double damage)
    {
        double before, after;
        if (building.Housing is { } housing)
        {
            HousingWearSystem.Accrue(world, building);
            before = housing.Wear;
            HousingService.ApplyDamage(world, building.Id, damage);
            after = housing.Wear;
        }
        else if (complex != null)
        {
            WoodworkingSystem.ApplyWear(world, complex);
            before = complex.Wear;
            WoodworkingSystem.ApplyWear(world, complex, damage);
            after = complex.Wear;
        }
        else return;

        var wear = world.City.Incidents.TornadoWear;
        if (after > before)
            wear[building.Id] = Math.Min(100, wear.GetValueOrDefault(building.Id) + after - before);
    }

    // Уменьшает остаток урона от торнадо после ручного ремонта здания.
    internal static void RecordRepair(World world, Guid buildingId, double repaired)
    {
        var wear = world.City.Incidents.TornadoWear;
        if (!wear.TryGetValue(buildingId, out double remaining)) return;
        if (remaining <= repaired) wear.Remove(buildingId);
        else wear[buildingId] = remaining - repaired;
    }

    // После завершения торнадо восстанавливает покров, поднимает оставшиеся деревья и снимает учтённый урон зданий.
    public static bool RestoreAll(World world)
    {
        var state = world.City.Incidents;
        if (state.Tornadoes.Count != 0) return false;
        bool restored = RestoreAllGround(world);
        bool treesRestored = state.GeneratedTreeFallCells.Count != 0;
        state.GeneratedTreeFallCells.Clear();
        state.RestoredGeneratedTrees.Clear();
        foreach (var tree in world.PlacedTrees.Where(tree => tree.IsFallen))
        {
            tree.FallDirection = null;
            treesRestored = true;
        }
        if (treesRestored) state.TreeFallRevision++;

        foreach (var (id, damage) in state.TornadoWear.ToArray())
        {
            if (world.City.Buildings.Find(building => building.Id == id)?.Housing != null)
            {
                HousingService.Repair(world, id, damage);
                restored = true;
            }
            else if (WoodworkingSystem.Find(world, id) is { } complex)
            {
                WoodworkingSystem.ApplyWear(world, complex, -damage);
                restored = true;
            }
        }
        state.TornadoWear.Clear();
        return restored || treesRestored;
    }

    // Поднимает или удаляет одно выбранное дерево, сохраняя состояние соседних деревьев.
    public static bool ResolveTree(World world, TornadoTree tree, bool restore)
    {
        var state = world.City.Incidents;
        if (tree.PlantedId is { } id)
        {
            if (world.PlacedTrees.Find(item => item.Id == id && item.IsFallen) is not { } placed) return false;
            if (restore) placed.FallDirection = null;
            else world.PlacedTrees.Remove(placed);
        }
        else
        {
            var position = tree.Position;
            if (state.GeneratedTreeFallDirection(position.X, position.Y, world.Seed) == null) return false;
            (restore ? state.RestoredGeneratedTrees : state.RemovedGeneratedTrees).Add(position);
        }
        state.TreeFallRevision++;
        return true;
    }

    // Убирает след торнадо с одной клетки и сообщает рендеру об изменении.
    public static bool RestoreGround(World world, RoadCell cell)
    {
        var state = world.City.Incidents;
        if (!state.BareGround.Remove(cell)) return false;
        state.GroundRevision++;
        return true;
    }

    // Убирает следы торнадо со всей карты одним обновлением слоя земли.
    public static bool RestoreAllGround(World world)
    {
        var state = world.City.Incidents;
        if (state.BareGround.Count == 0) return false;
        state.BareGround.Clear();
        state.GroundRevision++;
        return true;
    }
}
