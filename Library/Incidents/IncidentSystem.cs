using Library.Industry;
using Library.Models;
using Library.Population;
using Library.Simulation;
using Library.Transport;

namespace Library.Incidents;

public sealed class IncidentSystem : ISimulationSystem
{
    // Двигает активные торнадо по маршрутам и завершает те, которые дошли до конца.
    public void Update(World world, TimeSpan gameTimeStep)
    {
        RandomIncidentGenerator.Update(world);
        var state = world.City.Incidents;
        if (state.Tornadoes.Count == 0) return;
        var complexes = world.City.Woodworking.ToDictionary(complex => complex.BuildingId);
        var buildings = world.City.Buildings.Where(building => building.Housing != null || complexes.ContainsKey(building.Id))
            .ToDictionary(building => building.Cell);
        var trees = world.PlacedTrees.Where(tree => !tree.IsFallen).ToLookup(tree => new RoadCell(tree.X, tree.Y));
        var grid = new ConstructionGrid(world);
        foreach (var tornado in state.Tornadoes.ToArray())
        {
            double distance = tornado.SpeedKmH / 3.6 * gameTimeStep.TotalSeconds /
                (MovementTiming.GameSecondsPerMovementSecond * grid.ConstructionCellSizeMeters);
            while (distance > 0 && tornado.NextPoint < tornado.Route.Count)
            {
                var target = MapPosition.Center(tornado.Route[tornado.NextPoint]);
                var start = tornado.Position;
                double dx = target.X - start.X, dy = target.Y - start.Y;
                double remaining = Math.Sqrt(dx * dx + dy * dy);
                double step = Math.Min(remaining, distance);
                double fraction = remaining == 0 ? 1 : step / remaining;
                var end = new MapPosition(start.X + dx * fraction, start.Y + dy * fraction);
                ApplyEffects(world, grid, buildings, complexes, trees, tornado, start, end);
                tornado.Position = end;
                distance -= step;
                if (step == remaining) tornado.NextPoint++;
            }
            if (tornado.NextPoint == tornado.Route.Count)
            {
                state.Tornadoes.Remove(tornado);
                IncidentService.Log(world, "Торнадо завершил маршрут.");
            }
        }
    }

    // Наносит урон зданиям, валит деревья и оставляет более узкий след голой земли вдоль пройденного участка.
    private static void ApplyEffects(World world, ConstructionGrid grid, Dictionary<RoadCell, CityBuilding> buildings,
        Dictionary<Guid, WoodworkingComplex> complexes,
        ILookup<RoadCell, PlacedTree> trees, Tornado tornado, MapPosition start, MapPosition end)
    {
        double radius = tornado.Diameter / 2.0;
        double dx = end.X - start.X, dy = end.Y - start.Y;
        double lengthSquared = dx * dx + dy * dy;
        int left = Math.Max(0, (int)Math.Floor(Math.Min(start.X, end.X) - radius));
        int right = Math.Min(grid.Columns - 1, (int)Math.Floor(Math.Max(start.X, end.X) + radius));
        int top = Math.Max(0, (int)Math.Floor(Math.Min(start.Y, end.Y) - radius));
        int bottom = Math.Min(grid.Rows - 1, (int)Math.Floor(Math.Max(start.Y, end.Y) + radius));
        var state = world.City.Incidents;
        var bareGround = state.BareGround;
        double effectDistanceSquared = radius * radius;
        double scarDistanceSquared = effectDistanceSquared / 4;
        for (int x = left; x <= right; x++)
            for (int y = top; y <= bottom; y++)
            {
                double rx = x + .5 - start.X, ry = y + .5 - start.Y;
                double along = lengthSquared == 0 ? 0 : Math.Clamp((rx * dx + ry * dy) / lengthSquared, 0, 1);
                rx -= dx * along; ry -= dy * along;
                double distanceSquared = rx * rx + ry * ry;
                if (distanceSquared > effectDistanceSquared) continue;

                var cell = new RoadCell(x, y);
                if (state.GeneratedTreeFallCells.Add(cell)) state.TreeFallRevision++;
                if (state.RestoredGeneratedTrees.Count != 0)
                {
                    var (gx, gy) = grid.GetWorldPosition(x, y);
                    for (int tx = gx; tx < gx + ConstructionGrid.CellSize; tx++)
                        for (int ty = gy; ty < gy + ConstructionGrid.CellSize; ty++)
                            if (state.RestoredGeneratedTrees.Remove(new(tx, ty))) state.TreeFallRevision++;
                }
                if (buildings.TryGetValue(cell, out var building) && tornado.DamagedBuildings.Add(building.Id))
                    TornadoAftermath.ApplyBuildingDamage(world, building, complexes.GetValueOrDefault(building.Id), tornado.WearDamage);
                foreach (var tree in trees[cell])
                    if (!tree.IsFallen)
                    {
                        tree.FallDirection = (int)(world.City.NextRandom() % 8);
                        state.TreeFallRevision++;
                    }
                if (distanceSquared > scarDistanceSquared || bareGround.Contains(cell)) continue;
                var (groundX, groundY) = grid.GetWorldPosition(x, y);
                if (world.GetCell(groundX + 2, groundY + 2) is { Terrain: TerrainType.Plains or TerrainType.Forest or TerrainType.Hills })
                    if (bareGround.Add(cell)) state.GroundRevision++;
            }
    }
}
