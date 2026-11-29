using Library.Population;

namespace CityFoundation.Rendering;

public readonly record struct BuildingAppearanceKey(BuildingKind Kind, int Variant, HousingType? Housing, int Floors, int WearStage)
{
    public static BuildingAppearanceKey From(CityBuilding building, int variant) => new(building.Kind, variant,
        building.Housing?.Type, building.Housing?.Floors ?? 0, building.Housing?.AppearanceStage ?? 0);
}
