using Library.Models;

namespace Library.Incidents;

internal static class RandomIncidentGenerator
{
    private const int CityRadius = 12;

    // Разыгрывает события раз в игровой день и запускает их в назначенное время.
    internal static void Update(World world)
    {
        var state = world.City.Incidents;
        var settings = state.RandomEvents;
        if (!settings.Enabled) return;
        long elapsed = world.Clock.ElapsedTicks;
        long day = elapsed / TimeSpan.TicksPerDay;
        int minute = (int)(elapsed % TimeSpan.TicksPerDay / TimeSpan.TicksPerMinute);
        if (settings.LastCheckedDay != day)
        {
            settings.LastCheckedDay = day;
            Schedule(world, settings.Tornado, minute);
            Schedule(world, settings.FallenTree, minute);
            Schedule(world, settings.Breakdown, minute);
            Schedule(world, settings.Dump, minute);
        }

        if (IsDue(settings.Tornado, minute))
        {
            settings.Tornado.ScheduledMinute = null;
            if (state.Tornadoes.Count == 0) StartTornado(world);
        }
        if (IsDue(settings.FallenTree, minute))
        {
            settings.FallenTree.ScheduledMinute = null;
            FallTree(world);
        }
        if (IsDue(settings.Breakdown, minute) && BreakVehicle(world))
            settings.Breakdown.ScheduledMinute = null;
        if (IsDue(settings.Dump, minute))
        {
            settings.Dump.ScheduledMinute = null;
            PlaceDump(world);
        }
    }

    // При успешном розыгрыше выбирает случайную минуту среди оставшихся минут суток.
    private static void Schedule(World world, RandomIncidentRule rule, int minute) =>
        rule.ScheduledMinute = rule.Enabled && rule.Chance > 0 &&
            (rule.Chance == 100 || world.City.RandomDouble() * 100 < rule.Chance)
            ? Next(world, minute, RandomIncidentSettings.MinutesPerDay - 1) : null;

    // Проверяет, наступило ли назначенное время для разрешённого события.
    private static bool IsDue(RandomIncidentRule rule, int minute) =>
        rule.Enabled && rule.Chance > 0 && rule.ScheduledMinute is { } scheduled && scheduled <= minute;

    // Рисует короткий случайный маршрут и не выпускает его точки за пределы карты.
    private static void StartTornado(World world)
    {
        int width = world.TotalCellWidth / ConstructionGrid.CellSize;
        int height = world.TotalCellHeight / ConstructionGrid.CellSize;
        if (width <= 0 || height <= 0 || width == 1 && height == 1) return;
        var start = new RoadCell(Next(world, 0, width - 1), Next(world, 0, height - 1));
        int left = Math.Max(0, start.X - 30), right = Math.Min(width - 1, start.X + 30);
        int top = Math.Max(0, start.Y - 30), bottom = Math.Min(height - 1, start.Y + 30);
        for (int attempt = 0; attempt < 16; attempt++)
        {
            var end = new RoadCell(Next(world, left, right), Next(world, top, bottom));
            if (start == end) continue;
            IncidentService.StartTornado(world, [start, end], Next(world, 2, 8), Next(world, 25, 100));
            return;
        }
    }

    // Выбирает стоящее посаженное дерево и одну свободную дорогу рядом с ним.
    private static void FallTree(World world)
    {
        var candidates = world.PlacedTrees.Where(tree => !tree.IsFallen)
            .Select(tree => (Tree: tree, Roads: RoadNetwork.AdjacentCells(new(tree.X, tree.Y))
                .Where(cell => IncidentService.Inside(world, cell) && world.RoadNetwork.Roads.ContainsKey(cell) &&
                    !world.RoadNetwork.IsClosedToVehicles(cell)).ToArray()))
            .Where(item => item.Roads.Length > 0).ToArray();
        if (candidates.Length == 0) return;
        var choice = candidates[Next(world, 0, candidates.Length - 1)];
        IncidentService.FallTree(world, choice.Tree.Id, choice.Roads[Next(world, 0, choice.Roads.Length - 1)]);
    }

    // Выбирает исправную машину на дороге. Если машин нет, отложенная поломка ждёт.
    private static bool BreakVehicle(World world)
    {
        var candidates = world.City.Vehicles.Where(vehicle =>
            IncidentService.CanBreakVehicle(vehicle) && vehicle.IsOnRoad &&
            world.RoadNetwork.Roads.ContainsKey(new((int)vehicle.Position.X, (int)vehicle.Position.Y)) &&
            !world.City.Incidents.IsBroken(vehicle.Id)).ToArray();
        if (candidates.Length == 0) return false;
        IncidentService.BreakVehicle(world, candidates[Next(world, 0, candidates.Length - 1)].Id);
        return true;
    }

    // Ищет свободную сушу возле застройки, включая окраины, и выбирает радиус свалки.
    private static void PlaceDump(World world)
    {
        var buildings = world.City.Buildings;
        if (buildings.Count == 0) return;
        for (int attempt = 0; attempt < 48; attempt++)
        {
            var center = buildings[Next(world, 0, buildings.Count - 1)].Cell;
            int dx = Next(world, -CityRadius, CityRadius), dy = Next(world, -CityRadius, CityRadius);
            if (dx * dx + dy * dy > CityRadius * CityRadius) continue;
            var cell = new RoadCell(center.X + dx, center.Y + dy);
            if (!IncidentService.CanPlaceDump(world, cell)) continue;
            IncidentService.PlaceDump(world, cell, Next(world, 2, 8));
            return;
        }
    }

    // Возвращает случайное целое число, включая обе границы диапазона.
    private static int Next(World world, int min, int max) =>
        min + (int)(world.City.RandomDouble() * (max - min + 1));
}
