namespace Library.Commerce;

//справочник товаров и характеристик коммерческих объектов
public static class CommerceCatalog
{
    public static readonly CommerceProfile Shop = new(CommerceType.Shop, "Магазин",
        new CommerceProduct("Продукты", "кг", 90, 55, 1), 200, 4, 2, 12_000m, 25m);

    public static readonly CommerceProfile Cafe = new(CommerceType.Cafe, "Кафе",
        new CommerceProduct("Блюдо", "порц.", 250, 140, 1), 80, 2, 2, 18_000m, 35m);

    public static readonly CommerceProfile GasStation = new(CommerceType.GasStation, "Автозаправка",
        new CommerceProduct("Топливо", "л", 55, 38, 8), 500, 1, 1, 30_000m, 40m);

    public static IReadOnlyList<CommerceProfile> All { get; } = new[] { Shop, Cafe, GasStation };

    //возвращает характеристики по виду точки
    public static CommerceProfile Get(CommerceType type) => type switch
    {
        CommerceType.Shop => Shop,
        CommerceType.Cafe => Cafe,
        CommerceType.GasStation => GasStation,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //русское название вида точки
    public static string TypeTitle(CommerceType type) => type switch
    {
        CommerceType.Shop => "Магазин",
        CommerceType.Cafe => "Кафе",
        CommerceType.GasStation => "Автозаправка",
        _ => type.ToString()
    };
}
