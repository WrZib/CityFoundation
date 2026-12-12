using Library.Models;
using Library.Simulation;

namespace Library.Population;

public enum HousingType { Detached, Apartment, HighRise }

/// <summary>
/// Одна строительная ячейка. Квартира вмещает одно домохозяйство, до шести жителей.
/// </summary>
public sealed class HousingDetails
{
    public HousingType Type { get; set; }
    public int Floors { get; set; } = 1;
    public DateTime BuiltOn { get; set; } = GameClock.Epoch;
    public DateTime LastWearUpdate { get; set; } = GameClock.Epoch;
    public double Wear { get; set; }

    // В частном доме 1 квартира на этаж, в многоквартирном и высотном — по 2.
    public int ApartmentsPerFloor => Type == HousingType.Detached ? 1 : 2;
    public int Apartments => Type == HousingType.Detached ? 1 : Floors * ApartmentsPerFloor;
    public int ResidentsPerApartment => 6;
    public int Capacity => Apartments * ResidentsPerApartment;

    // Частные дома стареют быстрее (срок службы 60 лет), многоэтажные — медленнее (100 лет).
    public double ServiceLifeYears => Type == HousingType.Detached ? 60 : 100;

    // Дом считается пригодным для жилья, пока износ строго меньше 100%.
    public bool Habitable => Wear < 100;

    // Стадии визуального износа: 0 — хорошее состояние, 1 — средний износ (от 40%), 2 — критический (от 80%).
    public int AppearanceStage => Wear >= 80 ? 2 : Wear >= 40 ? 1 : 0;

    public string Title => Type switch
    {
        HousingType.Detached => "Частный дом",
        HousingType.Apartment => "Многоквартирный дом",
        _ => "Высотный дом"
    };

    public void Validate(DateTime now)
    {
        // Проверяем, что количество этажей соответствует типу здания
        bool floorsValid = Type switch
        {
            HousingType.Detached => Floors == 1,
            HousingType.Apartment => Floors is >= 2 and <= 5,
            HousingType.HighRise => Floors is >= 6 and <= 9,
            _ => false
        };

        // Комплексная проверка: этажность, отсутствие аномалий износа (NaN, Inf, выход за пределы 0-100) 
        // и хронологическая корректность дат (не из будущего, не раньше эпохи, дата износа не раньше постройки).
        if (!floorsValid ||
            !double.IsFinite(Wear) || Wear < 0 || Wear > 100 ||
            BuiltOn > now || BuiltOn < GameClock.Epoch ||
            LastWearUpdate < BuiltOn || LastWearUpdate > now)
        {
            throw new InvalidDataException("Некорректные характеристики жилого дома.");
        }
    }
}

/// <summary>
/// Данные интеграции только для чтения. Коммунальные службы и городские сервисы владеют своей логикой поставок, тарифов и реагирования.
/// </summary>
public sealed record HousingMetrics(
    Guid BuildingId,
    RoadCell Cell,
    RoadCell Entrance,
    int Floors,
    int Apartments,
    int Households,
    int Residents,
    int ResidentCapacity,
    int FreeApartments,
    double FloorAreaSquareMeters,
    double Wear,
    bool Habitable,
    double WaterCubicMetersPerDay,
    double ElectricityKwhPerDay,
    double WasteKgPerDay);

public sealed record ApartmentOccupancy(
    int Number,
    int Floor,
    Guid? HouseholdId,
    IReadOnlyList<Guid> ResidentIds);

public static class HousingService
{
    /// <summary>Возвращает срез по всем квартирам дома, включая информацию о заселении.</summary>
    public static IReadOnlyList<ApartmentOccupancy> GetApartments(World world, CityBuilding home)
    {
        if (home.Housing == null) return Array.Empty<ApartmentOccupancy>();

        // Создаем быстрый справочник: ID домохозяйства -> список ID живых жителей
        var living = world.City.Residents
            .Where(r => r.IsAlive)
            .ToLookup(r => r.HouseholdId, r => r.Id);

        // Отбираем семьи, которые привязаны к этому дому, имеют номер квартиры и живых жителей.
        // Словарь нужен для быстрого поиска семьи по номеру квартиры.
        var families = world.City.Households
            .Where(h => h.HomeId == home.Id && h.ApartmentNumber != null && living[h.Id].Any())
            .ToDictionary(h => h.ApartmentNumber!.Value);

        // Итерируемся по всем квартирам (от 1 до максимального количества), даже если они пустуют
        return Enumerable.Range(1, home.Housing.Apartments).Select(number =>
        {
            families.TryGetValue(number, out var family);

            // Вычисление этажа: (номер квартиры - 1) / квартир на этаже + 1.
            // Например, для 4-й квартиры в доме с 2 кв/этаж: (4-1)/2 + 1 = 2-й этаж.
            int floor = (number - 1) / home.Housing.ApartmentsPerFloor + 1;

            return new ApartmentOccupancy(
                number,
                floor,
                family?.Id,
                family == null ? Array.Empty<Guid>() : living[family.Id].ToArray());
        }).ToArray();
    }

    /// <summary>
    /// Считает количество живых жителей, привязанных к дому.
    /// </summary>
    public static int Residents(World world, Guid homeId)
    {
        // Сначала собираем ID всех домохозяйств этого дома
        var families = world.City.Households
            .Where(h => h.HomeId == homeId)
            .Select(h => h.Id)
            .ToHashSet();

        // Затем считаем только живых жителей, принадлежащих этим домохозяйствам
        return world.City.Residents
            .Count(r => r.IsAlive && families.Contains(r.HouseholdId));
    }

    /// <summary>
    /// Считает количество домохозяйств в доме, в которых есть живые жители.
    /// </summary>
    public static int Households(World world, Guid homeId)
    {
        // Собираем ID домохозяйств, в которых есть хотя бы один живой житель
        var occupied = world.City.Residents
            .Where(r => r.IsAlive)
            .Select(r => r.HouseholdId)
            .ToHashSet();

        // Считаем, сколько из них зарегистрировано в этом доме
        return world.City.Households
            .Count(h => h.HomeId == homeId && occupied.Contains(h.Id));
    }

    /// <summary>
    /// Проверяет, может ли семья заселиться в дом (есть ли свободные места и пригоден ли дом).
    /// </summary>
    public static bool FamilyHasRoom(World world, CityBuilding home, Household family)
    {
        // Проверка локального пространства: дом пригоден для жизни (или у него нет ограничений в модели) 
        // и в конкретной квартире проживает меньше 6 живых человек.
        bool apartmentHasSpace = home.Housing == null ||
            (home.Housing.Habitable &&
             family.MemberIds.Count(id => world.City.Residents.Any(r => r.Id == id && r.IsAlive)) < home.Housing.ResidentsPerApartment);

        // Проверка глобального пространства: общее число жителей дома меньше его максимальной вместимости
        bool homeHasSpace = Residents(world, home.Id) < home.Capacity;

        // Заселение возможно только если выполнены оба условия
        return apartmentHasSpace && homeHasSpace;
    }

    /// <summary>
    /// Формирует срез метрик по дому для интеграции с другими системами (ЖКХ, экология).
    /// </summary>
    public static HousingMetrics Describe(World world, CityBuilding home)
    {
        if (home.Kind != BuildingKind.Home)
            throw new ArgumentException("Выберите жилой дом.");

        int residents = Residents(world, home.Id);
        int families = Households(world, home.Id);
        var housing = home.Housing;

        // Запасные значения (фоллбэки) для старых домов, у которых нет модели износа
        int floors = housing?.Floors ?? 1;
        int apartments = housing?.Apartments ?? Math.Max(1, home.Capacity / 4);

        // Размер клетки в метрах (размер ячейки сетки умножаем на размер строительного модуля)
        double cellMeters = world.CellSizeMeters * ConstructionGrid.CellSize;

        return new HousingMetrics(
            BuildingId: home.Id,
            Cell: home.Cell,
            Entrance: home.Entrance,
            Floors: floors,
            Apartments: apartments,
            Households: families,
            Residents: residents,
            ResidentCapacity: home.Capacity,
            FreeApartments: Math.Max(0, apartments - families),

            // Расчет площади: квадрат размера клетки * коэффициент полезной площади (0.7) * этажность
            FloorAreaSquareMeters: cellMeters * cellMeters * .7 * floors,

            Wear: housing?.Wear ?? 0,
            Habitable: housing?.Habitable ?? true,

            // Нормы потребления на одного жителя в сутки: вода (0.2 куб.м), электричество (4 кВт*ч), мусор (1.1 кг)
            WaterCubicMetersPerDay: residents * .2,
            ElectricityKwhPerDay: residents * 4,
            WasteKgPerDay: residents * 1.1
        );
    }

    /// <summary>
    /// Восстанавливает дом (уменьшает износ).
    /// </summary>
    public static void Repair(World world, Guid homeId, double percentagePoints)
    {
        // Ремонт должен быть в пределах от 0 (исключительно) до 100 процентов
        if (!double.IsFinite(percentagePoints) || percentagePoints <= 0 || percentagePoints > 100)
            throw new ArgumentOutOfRangeException(nameof(percentagePoints));

        var home = world.City.Buildings
            .Single(b => b.Id == homeId && b.Kind == BuildingKind.Home);

        if (home.Housing == null)
            throw new InvalidOperationException("Для старого дома не задана модель износа.");

        // Сначала "догоняем" износ за прошедшие дни, чтобы не потерять накопленный прогресс старения
        HousingWearSystem.Accrue(world, home);

        // Уменьшаем износ, но не ниже нуля
        double before = home.Housing.Wear;
        home.Housing.Wear = Math.Max(0, before - percentagePoints);
        Library.Incidents.TornadoAftermath.RecordRepair(world, homeId, before - home.Housing.Wear);

        world.City.Revision++; // Уведомляем город об изменениях
        world.City.Log(world.Clock.Now, $"Ремонт: {home.Name}, износ {home.Housing.Wear:F1}%.");
    }

    /// <summary>
    /// Точка входа для аварий и стихийных бедствий (увеличивает износ).
    /// </summary>
    public static void ApplyDamage(World world, Guid homeId, double percentagePoints)
    {
        // Урон также ограничен разумными рамками от 0 до 100
        if (!double.IsFinite(percentagePoints) || percentagePoints <= 0 || percentagePoints > 100)
            throw new ArgumentOutOfRangeException(nameof(percentagePoints));

        var home = world.City.Buildings
            .Single(b => b.Id == homeId && b.Kind == BuildingKind.Home);

        if (home.Housing == null)
            throw new InvalidOperationException("Для старого дома не задана модель износа.");

        // Фиксируем накопленный износ до момента катастрофы
        HousingWearSystem.Accrue(world, home);

        // Увеличиваем износ, но не выше 100%
        home.Housing.Wear = Math.Min(100, home.Housing.Wear + percentagePoints);

        world.City.Revision++;
        world.City.Log(world.Clock.Now, $"Повреждение: {home.Name}, износ {home.Housing.Wear:F1}%.");
    }
}

/// <summary>
/// Система симуляции, отвечающая за постепенный износ жилых зданий с течением времени.
/// </summary>
public sealed class HousingWearSystem : ISimulationSystem
{
    /// <summary>
    /// Вызывается на каждом шаге симуляции. Проверяет, прошел ли новый игровой день,
    /// и если да, инициирует расчет износа для всех домов, требующих обновления.
    /// </summary>
    public void Update(World world, TimeSpan gameTimeStep)
    {
        // Защита от повторного начисления износа в один и тот же день. 
        // Если дата последнего пересчета совпадает с текущей, пропускаем итерацию.
        if (world.City.LastHousingWearDate == world.Clock.Now.Date)
            return;

        world.City.LastHousingWearDate = world.Clock.Now.Date;

        foreach (var home in world.City.Buildings.Where(b => b.Housing != null))
        {
            // Начисляем износ только если с последнего обновления конкретного дома прошел хотя бы 1 день
            if ((world.Clock.Now - home.Housing!.LastWearUpdate).TotalDays >= 1)
                Accrue(world, home);
        }
    }

    /// <summary>
    /// Начисляет износ для конкретного здания за прошедший период времени.
    /// Обновляет дату последнего расчета, проверяет смену стадии износа и логирует аварийные состояния.
    /// </summary>
    internal static void Accrue(World world, CityBuilding home)
    {
        var housing = home.Housing!;
        double days = (world.Clock.Now - housing.LastWearUpdate).TotalDays;

        // Если время не двигалось вперед (или назад), ничего не делаем
        if (days <= 0) return;

        // Запоминаем стадию и состояние до изменений, чтобы понять, нужно ли обновлять кэш города
        int stage = housing.AppearanceStage;
        bool habitable = housing.Habitable;

        // Формула износа: 100% делим на срок службы в днях (365.25 — среднее число дней в году с учетом високосных)
        // и умножаем на количество прошедших дней.
        housing.Wear = Math.Min(100, housing.Wear + days * 100 / (365.25 * housing.ServiceLifeYears));
        housing.LastWearUpdate = world.Clock.Now;

        // Если визуальная стадия изменилась или дом стал непригодным для жилья — бампаем ревизию
        if (stage != housing.AppearanceStage || habitable != housing.Habitable)
            world.City.Revision++;

        // Пишем в лог только в момент перехода дома в аварийное состояние
        if (habitable && !housing.Habitable)
            world.City.Log(world.Clock.Now, $"Дом {home.Name} требует капитального ремонта. Заселение закрыто.");
    }
}
