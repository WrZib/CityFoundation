namespace Library.ConstructionIndustry;

//справочник строительной промышленности: материалы, предприятия, рецепты и проекты
public static class ConstructionCatalog
{
    public const double WarehouseCapacity = 1000;
    public const double WorkPerCompanyPerHour = 10;
    public const int FacilityLimit = 128;

    public static readonly MaterialInfo Cement = new(BuildingMaterialType.Cement, "Цемент", "т", 1000);
    public static readonly MaterialInfo Concrete = new(BuildingMaterialType.Concrete, "Бетон", "м³", 1500);
    public static readonly MaterialInfo Brick = new(BuildingMaterialType.Brick, "Кирпич", "тыс. шт.", 800);
    public static IReadOnlyList<MaterialInfo> Materials { get; } = new[] { Cement, Concrete, Brick };

    public static readonly ProductionRecipe CementRecipe = new(ConstructionFacilityType.CementPlant,
        BuildingMaterialType.Cement, 2, new());

    //для выпуска бетона нужен цемент
    public static readonly ProductionRecipe ConcreteRecipe = new(ConstructionFacilityType.ConcretePlant,
        BuildingMaterialType.Concrete, 2, new() { [BuildingMaterialType.Cement] = 1 });

    public static readonly ProductionRecipe BrickRecipe = new(ConstructionFacilityType.BrickFactory,
        BuildingMaterialType.Brick, 2.5, new());

    public static IReadOnlyList<ProductionRecipe> Recipes { get; } = new[] { CementRecipe, ConcreteRecipe, BrickRecipe };

    //стоимость постройки предприятия
    public static decimal BuildCost(ConstructionFacilityType type) => type switch
    {
        ConstructionFacilityType.CementPlant => 35_000m,
        ConstructionFacilityType.ConcretePlant => 30_000m,
        ConstructionFacilityType.BrickFactory => 25_000m,
        ConstructionFacilityType.ConstructionCompany => 20_000m,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //число рабочих мест на предприятии
    public static int Jobs(ConstructionFacilityType type) => type switch
    {
        ConstructionFacilityType.CementPlant => 12,
        ConstructionFacilityType.ConcretePlant => 10,
        ConstructionFacilityType.BrickFactory => 10,
        ConstructionFacilityType.ConstructionCompany => 15,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //сколько сотрудников нужно для полной эффективности
    public static int RequiredStaff(ConstructionFacilityType type) => type switch
    {
        ConstructionFacilityType.CementPlant => 4,
        ConstructionFacilityType.ConcretePlant => 4,
        ConstructionFacilityType.BrickFactory => 3,
        ConstructionFacilityType.ConstructionCompany => 5,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //расходы на содержание предприятия за игровой час
    public static decimal HourlyExpense(ConstructionFacilityType type) => type switch
    {
        ConstructionFacilityType.CementPlant => 30m,
        ConstructionFacilityType.ConcretePlant => 25m,
        ConstructionFacilityType.BrickFactory => 20m,
        ConstructionFacilityType.ConstructionCompany => 30m,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //русское название предприятия
    public static string TypeTitle(ConstructionFacilityType type) => type switch
    {
        ConstructionFacilityType.CementPlant => "Цементный завод",
        ConstructionFacilityType.ConcretePlant => "Бетонный завод",
        ConstructionFacilityType.BrickFactory => "Кирпичный завод",
        ConstructionFacilityType.ConstructionCompany => "Строительная организация",
        _ => type.ToString()
    };

    //русское название материала
    public static string MaterialTitle(BuildingMaterialType type) => type switch
    {
        BuildingMaterialType.Cement => "Цемент",
        BuildingMaterialType.Concrete => "Бетон",
        BuildingMaterialType.Brick => "Кирпич",
        _ => type.ToString()
    };

    //единица измерения материала
    public static string Unit(BuildingMaterialType type) => type switch
    {
        BuildingMaterialType.Cement => "т",
        BuildingMaterialType.Concrete => "м³",
        BuildingMaterialType.Brick => "тыс. шт.",
        _ => ""
    };

    //находит рецепт для завода, у строительной организации рецепта нет
    public static ProductionRecipe? RecipeFor(ConstructionFacilityType type) =>
        Recipes.FirstOrDefault(r => r.FacilityType == type);

    //требуемые материалы для проекта
    public static Dictionary<BuildingMaterialType, double> RequiredMaterials(ConstructionProjectType type) => type switch
    {
        ConstructionProjectType.ResidentialHouse => new() { [BuildingMaterialType.Concrete] = 8, [BuildingMaterialType.Brick] = 12 },
        ConstructionProjectType.Infrastructure => new() { [BuildingMaterialType.Cement] = 10, [BuildingMaterialType.Concrete] = 10 },
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //объём работ по проекту
    public static double RequiredWork(ConstructionProjectType type) => type switch
    {
        ConstructionProjectType.ResidentialHouse => 50,
        ConstructionProjectType.Infrastructure => 80,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //денежное вознаграждение городу после сдачи проекта
    public static decimal Reward(ConstructionProjectType type) => type switch
    {
        ConstructionProjectType.ResidentialHouse => 30_000m,
        ConstructionProjectType.Infrastructure => 50_000m,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //русское название проекта
    public static string ProjectTitle(ConstructionProjectType type) => type switch
    {
        ConstructionProjectType.ResidentialHouse => "Жилой дом",
        ConstructionProjectType.Infrastructure => "Инфраструктурный объект",
        _ => type.ToString()
    };
}
