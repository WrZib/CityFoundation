using Library.Population;

namespace CityFoundation.Rendering;

/// <summary>
/// Составной ключ (record struct), однозначно определяющий визуальный облик здания.
/// Используется в системе рендеринга для кэширования и быстрого поиска нужных 
/// текстур, спрайтов или 3D-моделей без необходимости каждый раз пересчитывать параметры.
/// </summary>
public readonly record struct BuildingAppearanceKey(BuildingKind Kind, int Variant, HousingType? Housing, int Floors, int WearStage)
{

    internal bool IsWoodworking { get; init; }

    internal static BuildingAppearanceKey From(CityBuilding building, int variant, bool isWoodworking) =>
        isWoodworking ? From(building, 0) with { IsWoodworking = true } : From(building, variant);

    /// <summary>
    /// Фабричный метод для создания ключа внешнего вида на основе экземпляра здания.
    /// </summary>
    public static BuildingAppearanceKey From(CityBuilding building, int variant) => new(
        building.Kind,
        variant,
        // Безопасное извлечение данных о жилье (если Housing равен null, вернется null или 0)
        building.Housing?.Type,
        building.Housing?.Floors ?? 0,
        building.Housing?.AppearanceStage ?? 0
    );
}