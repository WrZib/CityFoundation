using Library.Finance;
using Library.Incidents;
using Library.Models;
using Library.Population;

namespace Library.Construction;

/// <summary>Placement, intersection and demolition rules without WPF dependencies.</summary>
public sealed class RoadConstructionService(World world)
{
    public bool IsBuildable(RoadCell cell)
    {
        if (!Inside(cell)) return false;
        for (int x = 0; x < ConstructionGrid.CellSize; x++)
        for (int y = 0; y < ConstructionGrid.CellSize; y++)
            if (world.GetCell(cell.X * ConstructionGrid.CellSize + x, cell.Y * ConstructionGrid.CellSize + y)?.IsBuildable != true) return false;
        return true;
    }

    public RoadPlacementFailure? CheckTerrain(RoadCell cell)
    {
        if (!Inside(cell)) return new(RoadFailure.OutsideWorld, cell, "Выбранная клетка находится за границей доступной строительной сетки.");
        for (int x = 0; x < ConstructionGrid.CellSize; x++)
        for (int y = 0; y < ConstructionGrid.CellSize; y++)
        {
            var terrain = world.GetCell(cell.X * ConstructionGrid.CellSize + x, cell.Y * ConstructionGrid.CellSize + y);
            if (terrain is null) return new(RoadFailure.UnavailableTerrain, cell, "Участок карты ещё не заполнен данными рельефа.");
            if (terrain.Value.IsBuildable) continue;
            if (terrain.Value.Terrain == TerrainType.Water) return new(RoadFailure.Water, cell, "Часть клетки находится в воде. Мосты пока не реализованы; выберите сушу.");
            if (terrain.Value.Terrain == TerrainType.Mountains) return new(RoadFailure.Mountains, cell, "Клетка находится в горах. Строительство здесь запрещено.");
            if (terrain.Value.Slope > 8) return new(RoadFailure.Slope, cell, $"Слишком крутой склон: {terrain.Value.Slope:F0}°, разрешено не более 8°.");
            return new(RoadFailure.UnavailableTerrain, cell, "Рельеф этой клетки не разрешает строительство. Нужна пригодность всей её площади.");
        }
        return null;
    }

    public RoadEditSession BeginEdit() => new(world, this);

    internal RoadEditResult Build(RoadCell start, RoadCell end, RoadType type, RoadDirection direction)
    {
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (!Inside(start) || !Inside(end)) return new(0, 0, new(RoadFailure.OutsideWorld, !Inside(start) ? start : end, "Начало или конец дороги находятся за границей карты."));
        if (type == RoadType.Highway) return new(0, 0, new(RoadFailure.Highway, start, "Магистрали создаются генератором мира. Выберите обычную или грунтовую дорогу."));
        bool horizontal = Math.Abs(end.X - start.X) >= Math.Abs(end.Y - start.Y);
        var roads = world.Roads.ToDictionary(r => r.Cell);
        int step = horizontal ? Math.Sign(end.X - start.X) : Math.Sign(end.Y - start.Y);
        if (step == 0) step = 1;
        int changed = 0;
        int requested = horizontal ? Math.Abs(end.X - start.X) + 1 : Math.Abs(end.Y - start.Y) + 1;
        RoadPlacementFailure? failure = null;
        foreach (var cell in Segment(start, end))
        {
            var building = world.City.Buildings.FirstOrDefault(b => b.Cell == cell);
            if (building != null) { failure = new(RoadFailure.Building, cell, $"Клетка занята зданием «{building.Name}». Обведите его дорогой или сначала снесите здание."); break; }
            failure = CheckTerrain(cell);
            if (failure != null) break;
            var axis = horizontal ? RoadAxis.Horizontal : RoadAxis.Vertical;
            if (roads.TryGetValue(cell, out var existing))
            {
                var before = (existing.Type, existing.Direction, existing.Axis, existing.OneWayFrom);
                if (existing.Axis != axis)
                {
                    existing.Axis = RoadAxis.Cross;
                    existing.Direction = RoadDirection.TwoWay;
                    existing.OneWayFrom = null;
                }
                else
                {
                    existing.Direction = direction;
                    existing.OneWayFrom = From(cell);
                }
                if (existing.Type != RoadType.Highway) existing.Type = type;
                if (before != (existing.Type, existing.Direction, existing.Axis, existing.OneWayFrom)) changed++;
            }
            else
            {
                if (IsTooClose(cell, horizontal, roads))
                { failure = new(RoadFailure.Spacing, cell, "Слишком близко к параллельной дороге или перекрёстку. Между параллельными улицами нужно оставить два пустых ряда клеток. Жёлтый ряд рядом с дорогой предназначен для зданий."); break; }
                roads.Add(cell, new Road(cell, type, direction, axis) { OneWayFrom = From(cell) });
                changed++;
            }
        }
        world.Roads = roads.Values.ToList();
        world.RebuildRoadNetwork();
        return new(changed, requested, failure ?? (changed == 0 ? new(RoadFailure.NoChange, start,
            "На выбранном участке уже такая дорога: её тип и направление не изменились. Для новой улицы зажмите ЛКМ и протяните линию в свободную клетку.") : null));

        RoadCell? From(RoadCell cell) => direction == RoadDirection.TwoWay ? null : horizontal
            ? new RoadCell(cell.X - step, cell.Y) : new RoadCell(cell.X, cell.Y - step);
    }

    private static bool IsTooClose(RoadCell cell, bool horizontal, IReadOnlyDictionary<RoadCell, Road> roads)
    {
        // Only twelve nearby cells matter; avoid scanning the entire city for every new cell.
        for (int across = -2; across <= 2; across++)
        {
            if (across == 0) continue;
            for (int along = -1; along <= 1; along++)
            {
                var next = horizontal ? new RoadCell(cell.X + along, cell.Y + across)
                    : new RoadCell(cell.X + across, cell.Y + along);
                if (roads.TryGetValue(next, out var road) &&
                    (road.Axis == RoadAxis.Cross || road.Axis == (horizontal ? RoadAxis.Horizontal : RoadAxis.Vertical)))
                    return true;
            }
        }
        return false;
    }

    internal RoadEditResult Erase(RoadCell start, RoadCell end)
    {
        if (!Inside(start) || !Inside(end)) return new(0, 0, new(RoadFailure.OutsideWorld, !Inside(start) ? start : end, "Участок сноса находится за пределами карты."));
        var cells = Segment(start, end).ToHashSet();
        if (start == end && world.RoadNetwork.Roads.TryGetValue(start, out var road))
        {
            foreach (int sign in new[] { -1, 1 })
            for (int distance = 1; distance < Math.Max(world.TotalCellWidth, world.TotalCellHeight); distance++)
            {
                var next = road.Axis == RoadAxis.Vertical ? new RoadCell(start.X, start.Y + sign * distance)
                    : new RoadCell(start.X + sign * distance, start.Y);
                if (!world.RoadNetwork.Roads.TryGetValue(next, out var other) ||
                    other.Axis == RoadAxis.Cross || other.Axis != road.Axis) break;
                cells.Add(next);
            }
        }
        int removed = world.Roads.RemoveAll(r => cells.Contains(r.Cell));
        world.RebuildRoadNetwork();
        return new(removed, cells.Count, removed == 0 ? new(RoadFailure.NoRoad, start, "На выбранном участке нет дороги для сноса. Для удаления здания используйте «Снести здание».") : null);
    }

    internal void UpdateBuildingsAfterRoadRemoval(IReadOnlyList<Road> original)
    {
        var before = original.Select(r => r.Cell).ToHashSet();
        var after = world.RoadNetwork.Roads;
        var buildings = new CityBuildingService();
        foreach (var building in world.City.Buildings.ToArray())
        {
            var adjacent = RoadNetwork.AdjacentCells(building.Cell).ToArray();
            if (!adjacent.Any(before.Contains)) continue;
            var remaining = adjacent.Where(after.ContainsKey).ToArray();
            if (remaining.Length == 0) buildings.Remove(world, building.Id);
            else if (!after.ContainsKey(building.Entrance))
            {
                building.Entrance = remaining[0];
                world.City.Revision++;
            }
        }
        // Routes may have been evaluated during the preview using the old building entrance.
        world.RebuildRoadNetwork();
    }

    private bool Inside(RoadCell cell) => cell.X >= 0 && cell.Y >= 0 && cell.X < world.TotalCellWidth / ConstructionGrid.CellSize && cell.Y < world.TotalCellHeight / ConstructionGrid.CellSize;

    private IEnumerable<RoadCell> Segment(RoadCell start, RoadCell end)
    {
        int columns = world.TotalCellWidth / ConstructionGrid.CellSize;
        int rows = world.TotalCellHeight / ConstructionGrid.CellSize;
        if (start.X < 0 || start.Y < 0 || start.X >= columns || start.Y >= rows ||
            end.X < 0 || end.Y < 0 || end.X >= columns || end.Y >= rows) yield break;
        bool horizontal = Math.Abs(end.X - start.X) >= Math.Abs(end.Y - start.Y);
        int count = horizontal ? Math.Abs(end.X - start.X) : Math.Abs(end.Y - start.Y);
        int step = horizontal ? Math.Sign(end.X - start.X) : Math.Sign(end.Y - start.Y);
        for (int i = 0; i <= count; i++)
            yield return horizontal ? new(start.X + step * i, start.Y) : new(start.X, start.Y + step * i);
    }

    internal static List<Road> Copy(IEnumerable<Road> roads) => roads.Select(r =>
        new Road(r.Cell, r.Type, r.Direction, r.Axis) { OneWayFrom = r.OneWayFrom }).ToList();
}

/// <summary>Previews always start from the original snapshot, preventing ghost edits when the drag changes axis.</summary>
public sealed class RoadEditSession
{
    private readonly World world;
    private readonly RoadConstructionService service;
    private readonly List<Road> original;
    private readonly FinanceService financeService = new();

    private bool finished;
    private bool erasing;

    private const decimal DirtRoadCost = 500m;
    private const decimal OrdinaryRoadCost = 1000m;

    public RoadEditResult LastResult { get; private set; } = new(0, 0);

    internal RoadEditSession(World world, RoadConstructionService service)
    {
        this.world = world;
        this.service = service;
        original = RoadConstructionService.Copy(world.Roads);
    }

    public RoadEditResult Preview(
        RoadCell start,
        RoadCell end,
        RoadType type,
        RoadDirection direction,
        bool erase = false)
    {
        if (finished)
            throw new InvalidOperationException("Редактирование уже завершено.");

        Restore();

        erasing = erase;

        LastResult = erase
            ? service.Erase(start, end)
            : service.Build(start, end, type, direction);

        return LastResult;
    }

    public RoadEditResult Commit()
    {
        if (finished)
            return LastResult;

        if (erasing && LastResult.HasChanges)
        {
            service.UpdateBuildingsAfterRoadRemoval(original);
            IncidentCleanup.AfterRoadRemoval(world);
        }
        else if (!erasing && LastResult.HasChanges)
        {
            decimal totalCost = 0;
            RoadCell firstChangedCell = new(0, 0);

            foreach (var road in world.Roads)
            {
                Road? oldRoad = null;

                foreach (var originalRoad in original)
                {
                    if (originalRoad.Cell == road.Cell)
                    {
                        oldRoad = originalRoad;
                        break;
                    }
                }

                bool changed = oldRoad == null ||
                    oldRoad.Type != road.Type ||
                    oldRoad.Direction != road.Direction ||
                    oldRoad.Axis != road.Axis ||
                    oldRoad.OneWayFrom != road.OneWayFrom;

                if (!changed)
                    continue;

                if (totalCost == 0)
                    firstChangedCell = road.Cell;

                if (road.Type == RoadType.Dirt)
                    totalCost += DirtRoadCost;
                else if (road.Type == RoadType.Ordinary)
                    totalCost += OrdinaryRoadCost;
            }

            var finance = world.City.Finance;

            if (totalCost > finance.Balance)
            {
                decimal available = finance.Balance;

                Restore();

                LastResult = new RoadEditResult(
                    0,
                    LastResult.RequestedCells,
                    new RoadPlacementFailure(
                        RoadFailure.InsufficientFunds,
                        firstChangedCell,
                        $"Недостаточно средств. Требуется {totalCost}, доступно {available}."));
            }
            else if (totalCost > 0)
            {
                financeService.AddExpense(
                    finance,
                    totalCost,
                    "Строительство дорог",
                    finance.LastProcessedDate);
            }
        }

        finished = true;
        return LastResult;
    }

    public void Cancel()
    {
        if (!finished)
            Restore();

        finished = true;
    }

    private void Restore()
    {
        world.Roads = RoadConstructionService.Copy(original);
        world.RebuildRoadNetwork();
    }
}
