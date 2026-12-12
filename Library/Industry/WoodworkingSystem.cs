using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Industry;

public sealed class WoodworkingComplex
{
    public Guid BuildingId { get; set; }
    public int Boards { get; set; }
    public long Fences { get; set; }
    public long Benches { get; set; }
    public long Sofas { get; set; }
    public int NextProduct { get; set; }
    public bool CycleStarted { get; set; }
    public double Wear { get; set; }
    public DateTime LastWearUpdate { get; set; }
    public long LastMinute { get; set; }
    public string Status { get; set; } = "Накопление досок";
}

public sealed class WoodworkingSystem : ISimulationSystem
{
    public const int TargetBoards = 500;
    public const int BoardsPerWood = 5;
    public const int BoardsPerMinute = 100;
    public const double RepairAmount = 25;
    private const double LifetimeDays = 60 * 365.25;
    private static readonly (string Name, int Cost)[] Recipes =
        [("Забор", 8), ("Лавочка", 12), ("Диван", 20)];

    // Возвращает название следующего изделия и количество досок для его выпуска.
    public static (string Name, int Cost) NextRecipe(WoodworkingComplex complex) => Recipes[complex.NextProduct];

    // Находит данные производства по идентификатору здания комплекса.
    public static WoodworkingComplex? Find(World world, Guid id) =>
        world.City.Woodworking.Find(complex => complex.BuildingId == id);

    // Строит рабочее здание и регистрирует его как деревообрабатывающий комплекс с собственным запасом.
    public static CityBuilding Place(World world, RoadCell cell)
    {
        var building = new CityBuildingService().Place(world, cell, BuildingKind.Workplace);
        building.Name = "Деревообрабатывающий комплекс";
        world.City.Woodworking.Add(new WoodworkingComplex
        {
            BuildingId = building.Id,
            LastWearUpdate = world.Clock.Now,
            LastMinute = world.Clock.ElapsedTicks / TimeSpan.TicksPerMinute
        });
        return building;
    }

    // Снижает износ комплекса и учитывает, какая часть урона от торнадо уже устранена этим ремонтом.
    public static void Repair(World world, Guid buildingId)
    {
        var complex = Find(world, buildingId) ?? throw new InvalidOperationException("Комплекс снесён.");
        ApplyWear(world, complex);
        double before = complex.Wear;
        ApplyWear(world, complex, -RepairAmount);
        Library.Incidents.TornadoAftermath.RecordRepair(world, buildingId, before - complex.Wear);
        world.City.Log(world.Clock.Now, $"Деревообрабатывающий комплекс отремонтирован. Износ {complex.Wear:F1}%.");
    }

    // Начисляет износ за прошедшее время и при необходимости применяет повреждение или ремонт.
    internal static void ApplyWear(World world, WoodworkingComplex complex, double change = 0)
    {
        var now = world.Clock.Now;
        double days = Math.Max(0, (now - complex.LastWearUpdate).TotalDays);
        complex.Wear = Math.Clamp(Math.Min(100, complex.Wear + days * 100 / LifetimeDays) + change, 0, 100);
        complex.LastWearUpdate = now;
    }

    // Раз в игровую минуту берёт сырьё с общего склада, пополняет запас досок и выпускает изделия по очереди.
    public void Update(World world, TimeSpan gameTimeStep)
    {
        long minute = world.Clock.ElapsedTicks / TimeSpan.TicksPerMinute;
        foreach (var complex in world.City.Woodworking)
        {
            if (minute <= complex.LastMinute) continue;
            complex.LastMinute = minute;
            ApplyWear(world, complex);
            if (complex.Wear >= 100)
            {
                complex.Status = "Производство остановлено: требуется ремонт.";
                continue;
            }

            var stock = world.ExtractionSystem?.Storage;
            int requested = Math.Min(BoardsPerMinute, Math.Max(0, TargetBoards - complex.Boards));
            double wood = Math.Min(requested / (double)BoardsPerWood, stock?.GetCurrentStock(ResourceType.Wood) ?? 0);
            int made = (int)Math.Floor(wood * BoardsPerWood + 1e-9);
            if (made > 0)
            {
                stock!.RemoveResource(ResourceType.Wood, made / (double)BoardsPerWood);
                complex.Boards += made;
            }

            if (!complex.CycleStarted)
            {
                complex.CycleStarted = complex.Boards >= TargetBoards;
                complex.Status = complex.CycleStarted ? "Запас готов. Следующий этап — выпуск изделий."
                    : made > 0 ? $"Изготовлено досок за минуту: {made}." : "Ожидание древесины на общем складе.";
                continue;
            }

            var recipe = NextRecipe(complex);
            if (complex.Boards < recipe.Cost)
            {
                complex.Status = $"Для изделия «{recipe.Name}» нужно {recipe.Cost} досок.";
                continue;
            }

            complex.Boards -= recipe.Cost;
            switch (complex.NextProduct)
            {
                case 0: complex.Fences++; break;
                case 1: complex.Benches++; break;
                case 2: complex.Sofas++; break;
            }
            complex.NextProduct = (complex.NextProduct + 1) % Recipes.Length;
            complex.Status = made > 0
                ? $"Выпуск за минуту\nДоски — {made}\n{recipe.Name} — 1"
                : $"Выпущено изделие «{recipe.Name}».";
        }
    }

    // Проверяет при загрузке, что у комплекса есть здание, а запасы, износ и этап производства допустимы.
    internal static void Validate(World world, IReadOnlyDictionary<Guid, CityBuilding> buildings)
    {
        long minute = world.Clock.ElapsedTicks / TimeSpan.TicksPerMinute;
        var seen = new HashSet<Guid>();
        if (world.City.Woodworking == null || world.City.Woodworking.Any(complex =>
            complex == null || !seen.Add(complex.BuildingId) ||
            !buildings.TryGetValue(complex.BuildingId, out var building) || building.Kind != BuildingKind.Workplace ||
            complex.Boards < 0 || complex.NextProduct is < 0 or > 2 ||
            complex.Fences < 0 || complex.Benches < 0 || complex.Sofas < 0 ||
            complex.Wear is < 0 or > 100 || !double.IsFinite(complex.Wear) ||
            complex.LastWearUpdate < GameClock.Epoch || complex.LastWearUpdate > world.Clock.Now ||
            complex.LastMinute < 0 || complex.LastMinute > minute))
            throw new InvalidDataException("Некорректные данные деревообрабатывающего комплекса.");
    }
}
