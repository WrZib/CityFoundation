using Library.Construction;
using Library.Models;
using Library.Simulation;
using Library.Transport;

namespace Library.Population;

public sealed class DemoDistrictService
{
    public void Create(World world)
    {
        if (world.City.Buildings.Count > 0 || world.City.Residents.Count > 0)
            throw new InvalidOperationException("Демонстрационный район создаётся в пустом городе. Можно создать новый мир через меню игры.");
        var construction = new RoadConstructionService(world);
        var candidates = world.Roads.SelectMany(r => RoadNetwork.AdjacentCells(r.Cell))
            .Distinct().Where(cell => !world.RoadNetwork.Roads.ContainsKey(cell) && construction.IsBuildable(cell))
            .OrderBy(cell => cell.X).ThenBy(cell => cell.Y).ToList();
        if (candidates.Count < 5) throw new InvalidOperationException("Недостаточно свободной пригодной земли рядом с дорогами для района.");
        var center = world.Roads[world.Roads.Count / 4].Cell;
        candidates = candidates.OrderBy(c => Math.Abs(c.X - center.X) + Math.Abs(c.Y - center.Y))
            .Take(100).OrderBy(c => c.X).ThenBy(c => c.Y).ToList();

        var day = world.Clock.Now.Date;
        if (world.Clock.Now.TimeOfDay.TotalHours > 7.25) day = day.AddDays(1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        world.Clock = GameClock.Restore((day.AddHours(7.25) - GameClock.Epoch).Ticks, 0, world.Clock.Speed, false);
        world.City.LastDemographyDate = day;
        var builder = new CityBuildingService(); var people = new PopulationService();
        // Spread destinations along the road instead of stacking everything at one entrance.
        var homes = new[] { candidates[0], candidates[candidates.Count / 8], candidates[candidates.Count / 4] }.Distinct().ToList();
        foreach (var candidate in candidates)
            if (homes.Count < 3 && !homes.Contains(candidate)) homes.Add(candidate);
        foreach (var cell in homes) people.SettleFamily(world, builder.PlaceHome(world, cell, HousingType.Detached, 1).Id);
        var other = candidates.Where(c => !homes.Contains(c)).ToList();
        var workplace = builder.Place(world, other[^1], BuildingKind.Workplace); workplace.RequiredEducation = EducationLevel.Secondary;
        var school = builder.Place(world, other[(other.Count - 1) / 2], BuildingKind.School);
        // A due pregnancy lets the next-day action demonstrate demography without waiting 280 days.
        world.City.Households[0].ExpectedBirthDate = day.AddDays(1);
        try { TransitSystem.CreateLine(world, world.City.Buildings.Select(b => b.Id)); }
        catch (InvalidOperationException ex) { world.City.Log(world.Clock.Now, "Автобус не запущен: " + ex.Message); }
        PopulationSystem.AssignActivities(world);
        world.City.Log(world.Clock.Now, "Демонстрационный район готов. Отправление жителей в 07:30; работа и занятия с 08:00.");
    }
}
