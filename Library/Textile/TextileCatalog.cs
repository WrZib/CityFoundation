using Library.Personnel;

namespace Library.Textile;

/// <summary>Deterministic teaching rates and conversions, with a separate recipe for each stage.</summary>
public static class TextileCatalog
{
    public static IReadOnlyList<TextileMaterial> Materials { get; } = Array.AsReadOnly(new TextileMaterial[]
    {
        new(MaterialKind.Cotton, "Хлопок", "кг", StorageKind.Raw),
        new(MaterialKind.Wool, "Шерсть", "кг", StorageKind.Raw),
        new(MaterialKind.SyntheticFiber, "Синтетическое волокно", "кг", StorageKind.Raw),
        new(MaterialKind.Yarn, "Пряжа", "кг", StorageKind.Yarn),
        new(MaterialKind.Fabric, "Ткань", "м", StorageKind.Fabric),
        new(MaterialKind.TShirt, "Футболки", "шт.", StorageKind.Products),
        new(MaterialKind.Shirt, "Рубашки", "шт.", StorageKind.Products),
        new(MaterialKind.Trousers, "Брюки", "шт.", StorageKind.Products),
        new(MaterialKind.Towel, "Полотенца", "шт.", StorageKind.Products)
    });

    public static IReadOnlyList<ProcessRecipe> Recipes { get; } = Array.AsReadOnly(new ProcessRecipe[]
    {
        Recipe("cotton-yarn", "Пряжа из хлопка", MaterialKind.Cotton, 2, MaterialKind.Yarn, 1, TextileStage.Spinning, 6),
        Recipe("wool-yarn", "Пряжа из шерсти", MaterialKind.Wool, 2, MaterialKind.Yarn, 1, TextileStage.Spinning, 6),
        Recipe("synthetic-yarn", "Пряжа из синтетики", MaterialKind.SyntheticFiber, 2, MaterialKind.Yarn, 1, TextileStage.Spinning, 6),
        Recipe("fabric", "Ткань", MaterialKind.Yarn, 2, MaterialKind.Fabric, 3, TextileStage.Weaving, 8),
        Recipe("t-shirt", "Футболки", MaterialKind.Fabric, 3, MaterialKind.TShirt, 2, TextileStage.Sewing, 10),
        Recipe("shirt", "Рубашки", MaterialKind.Fabric, 2, MaterialKind.Shirt, 1, TextileStage.Sewing, 10),
        Recipe("trousers", "Брюки", MaterialKind.Fabric, 3, MaterialKind.Trousers, 1, TextileStage.Sewing, 10),
        Recipe("towel", "Полотенца", MaterialKind.Fabric, 3, MaterialKind.Towel, 2, TextileStage.Sewing, 8)
    });

    public static TextileMaterial Material(MaterialKind kind) =>
        Enum.IsDefined(kind) ? Materials[(int)kind] : throw new ArgumentOutOfRangeException(nameof(kind));

    public static JobRole Role(TextileStage stage) => stage switch
    {
        TextileStage.Spinning => JobRole.Spinner,
        TextileStage.Weaving => JobRole.Weaver,
        TextileStage.Sewing => JobRole.Seamster,
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static MachineKind Machine(TextileStage stage) => stage switch
    {
        TextileStage.Spinning => MachineKind.SpinningFrame,
        TextileStage.Weaving => MachineKind.Loom,
        TextileStage.Sewing => MachineKind.SewingMachine,
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static string WorkshopName(TextileStage stage) => stage switch
    {
        TextileStage.Spinning => "Прядильный цех",
        TextileStage.Weaving => "Ткацкий цех",
        TextileStage.Sewing => "Швейный цех",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    private static ProcessRecipe Recipe(string code, string name, MaterialKind input, int consumed, MaterialKind output, int produced,
        TextileStage stage, int work) => new(code, name, input, consumed, output, produced, new(stage, Machine(stage), Role(stage), work));
}
