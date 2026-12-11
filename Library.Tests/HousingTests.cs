using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Library.Models;
using Library.Population;
using Library.Simulation;
using Xunit;

namespace Library.Tests;

// ============================================================
// Базовые тесты свойств дома
// ============================================================
public sealed class HousingDetailsTests
{
    private static readonly DateTime Now = GameClock.Epoch.AddYears(1);

    private static HousingDetails Make(HousingType type = HousingType.Detached, int floors = 1, double wear = 0) => new()
    {
        Type = type,
        Floors = floors,
        Wear = wear
    };

    /// <summary>
    /// Проверяет, что метод Validate пропускает корректные конфигурации дома 
    /// и выбрасывает InvalidDataException при недопустимом количестве этажей или износе.
    /// </summary>
    [Fact]
    public void Validate_AcceptsValidAndRejectsInvalid()
    {
        // Валидные конфигурации не должны вызывать исключений
        Make(HousingType.Detached, 1).Validate(Now);
        Make(HousingType.Apartment, 3).Validate(Now);
        Make(HousingType.HighRise, 9).Validate(Now);

        // Невалидные этажи (нарушение допустимого диапазона для каждого типа)
        Assert.Throws<InvalidDataException>(() => Make(HousingType.Detached, 2).Validate(Now));
        Assert.Throws<InvalidDataException>(() => Make(HousingType.Apartment, 6).Validate(Now));

        // Невалидный износ (отрицательный или превышающий 100%)
        Assert.Throws<InvalidDataException>(() => Make(wear: -1).Validate(Now));
        Assert.Throws<InvalidDataException>(() => Make(wear: 101).Validate(Now));
    }

    /// <summary>
    /// Проверяет, что уровень износа правильно влияет на визуальную стадию (AppearanceStage) 
    /// и флаг пригодности для проживания (Habitable). Тестируются граничные значения.
    /// </summary>
    [Theory]
    [InlineData(0, true, 0)]
    [InlineData(39.9, true, 0)]
    [InlineData(40, true, 1)]
    [InlineData(80, true, 2)]
    [InlineData(100, false, 2)]
    public void Wear_DrivesHabitableAndStage(double wear, bool habitable, int stage)
    {
        var h = Make(wear: wear);
        Assert.Equal(habitable, h.Habitable);
        Assert.Equal(stage, h.AppearanceStage);
    }

    /// <summary>
    /// Проверяет корректность вычисляемых свойств (количество квартир, вместимость и заголовок).
    /// </summary>
    [Fact]
    public void ComputedProperties_AreCorrect()
    {
        // Проверка для частного дома (1 квартира, 6 мест)
        var detached = Make(HousingType.Detached, 1);
        Assert.Equal(1, detached.Apartments);
        Assert.Equal(6, detached.Capacity);
        Assert.Equal("Частный дом", detached.Title);

        // Проверка для 3-этажного многоквартирного дома
        var apartment = Make(HousingType.Apartment, 3);
        Assert.Equal(6, apartment.Apartments); // 3 этажа * 2
        Assert.Equal(36, apartment.Capacity);  // 6 кв * 6 мест
        Assert.Equal("Многоквартирный дом", apartment.Title);
    }
}

// ============================================================
// Тесты сервиса (поселение, метрики, ремонт)
// ============================================================
public sealed class HousingServiceTests
{
    /// <summary>
    /// Проверяет, что метод GetApartments правильно вычисляет этаж для конкретной квартиры 
    /// и корректно связывает её с домохозяйством и списком его живых жителей.
    /// </summary>
    [Fact]
    public void GetApartments_CalculatesFloorsAndOccupancy()
    {
        var world = HousingTestFactory.CreateWorld();
        var home = HousingTestFactory.AddHome(world, HousingType.Apartment, floors: 3); // 6 квартир

        var hh = HousingTestFactory.AddHousehold(world, home, apartmentNumber: 4);
        HousingTestFactory.AddResident(world, hh);

        var result = HousingService.GetApartments(world, home);

        Assert.Equal(6, result.Count);
        var apt4 = result.Single(a => a.Number == 4);
        Assert.Equal(2, apt4.Floor); // Проверка формулы: (4-1)/2 + 1 = 2
        Assert.Equal(hh.Id, apt4.HouseholdId);
        Assert.Single(apt4.ResidentIds);
    }

    /// <summary>
    /// Проверяет, что метод Residents подсчитывает только живых жителей, 
    /// игнорируя умерших (IsAlive == false).
    /// </summary>
    [Fact]
    public void Residents_CountsOnlyAlive()
    {
        var world = HousingTestFactory.CreateWorld();
        var home = HousingTestFactory.AddHome(world);
        var hh = HousingTestFactory.AddHousehold(world, home);

        HousingTestFactory.AddResident(world, hh, alive: true);
        HousingTestFactory.AddResident(world, hh, alive: false); // Мертвый

        Assert.Equal(1, HousingService.Residents(world, home.Id));
    }

    /// <summary>
    /// Проверяет метод FamilyHasRoom: возможность заселения зависит от наличия свободных мест 
    /// в квартире/доме и от того, пригоден ли дом для проживания (износ < 100%).
    /// </summary>
    [Fact]
    public void FamilyHasRoom_ChecksCapacityAndHabitable()
    {
        var world = HousingTestFactory.CreateWorld();
        var home = HousingTestFactory.AddHome(world); // 6 мест
        var family = HousingTestFactory.AddHousehold(world, home);

        Assert.True(HousingService.FamilyHasRoom(world, home, family)); // Есть место

        // Заполняем квартиру до отказа (добавляем 6 человек)
        for (int i = 0; i < 6; i++) HousingTestFactory.AddResident(world, family);
        Assert.False(HousingService.FamilyHasRoom(world, home, family)); // Нет места

        // Проверяем, что в дом с износом 100% (непригодный) заселиться нельзя
        var brokenHome = HousingTestFactory.AddHome(world, wear: 100);
        Assert.False(HousingService.FamilyHasRoom(world, brokenHome, family));
    }

    /// <summary>
    /// Проверяет, что метод Describe собирает и корректно рассчитывает 
    /// комплексные метрики дома (этажи, количество жителей, износ, потребление ресурсов).
    /// </summary>
    [Fact]
    public void Describe_ReturnsCorrectMetrics()
    {
        var world = HousingTestFactory.CreateWorld();
        var home = HousingTestFactory.AddHome(world, HousingType.Apartment, floors: 2, wear: 50);
        var family = HousingTestFactory.AddHousehold(world, home);
        HousingTestFactory.AddResident(world, family);
        HousingTestFactory.AddResident(world, family);

        var m = HousingService.Describe(world, home);

        Assert.Equal(2, m.Floors);
        Assert.Equal(4, m.Apartments); // 2 этажа * 2
        Assert.Equal(2, m.Residents);
        Assert.Equal(50, m.Wear);
        Assert.Equal(2 * 0.2, m.WaterCubicMetersPerDay, 3); // 2 жителя * 0.2
    }

    /// <summary>
    /// Проверяет, что методы Repair и ApplyDamage изменяют износ, 
    /// корректно ограничивая его в пределах от 0 до 100, и влияют на пригодность дома.
    /// </summary>
    [Fact]
    public void RepairAndDamage_ChangeWearAndClampToBounds()
    {
        var world = HousingTestFactory.CreateWorld();
        var home = HousingTestFactory.AddHome(world, wear: 50);

        // Ремонт уменьшает износ
        HousingService.Repair(world, home.Id, 20);
        Assert.Equal(30, home.Housing!.Wear);

        // Повреждение увеличивает износ, но не выше 100%
        HousingService.ApplyDamage(world, home.Id, 90);
        Assert.Equal(100, home.Housing!.Wear); // 30 + 90 = 120, зажимается до 100
        Assert.False(home.Housing!.Habitable); // Дом становится непригодным
    }
}

// ============================================================
// Тесты системы износа
// ============================================================
public sealed class HousingWearSystemTests
{
    /// <summary>
    /// Проверяет, что система начисляет износ пропорционально прошедшим дням, 
    /// но делает это строго один раз в игровой день (повторный вызов не дублирует износ).
    /// </summary>
    [Fact]
    public void Update_AdvancesWearOncePerDay()
    {
        var world = HousingTestFactory.CreateWorld();
        // Сдвигаем дату, чтобы система не пропустила расчет
        world.City.LastHousingWearDate = world.Clock.Now.Date.AddDays(-1);

        var home = HousingTestFactory.AddHome(world, lastWear: world.Clock.Now.AddDays(-2));

        new HousingWearSystem().Update(world, TimeSpan.FromHours(1));

        var expected = 2 * 100 / (365.25 * 60); // 2 дня для 60-летнего дома
        Assert.True(Math.Abs(expected - home.Housing!.Wear) < 1e-5);

        // Повторный вызов в тот же день не должен увеличивать износ
        new HousingWearSystem().Update(world, TimeSpan.FromHours(1));
        Assert.True(Math.Abs(expected - home.Housing!.Wear) < 1e-5);
    }

    /// <summary>
    /// Проверяет, что даже при огромном скачке времени (симуляция 100 лет), 
    /// максимальный износ не превысит 100%.
    /// </summary>
    [Fact]
    public void Update_CapsWearAt100()
    {
        var world = HousingTestFactory.CreateWorld();
        world.City.LastHousingWearDate = world.Clock.Now.Date.AddDays(-1);

        var home = HousingTestFactory.AddHome(world, wear: 99.99, lastWear: world.Clock.Now.AddYears(-100));

        new HousingWearSystem().Update(world, TimeSpan.FromHours(1));

        Assert.Equal(100.0, home.Housing!.Wear); // Не 199.99, а строго 100
    }
}

// ============================================================
// Фабрика для тестов
// ============================================================
internal static class HousingTestFactory
{
    /// <summary>
    /// Создает тестовый мир (World) с готовыми к работе зависимостями.
    /// </summary>
    public static World CreateWorld()
    {
        var world = new World();
        // Если у вас World требует ручной инициализации Clock и City, раскомментируйте:
        // world.Clock = new GameClock(); 
        // world.City = new City();

        // Фикс для HousingWearSystem: сдвигаем дату, чтобы тесты износа срабатывали
        // (иначе система посчитает, что износ уже начислялся сегодня, и пропустит расчет)
        if (world.City != null)
            world.City.LastHousingWearDate = world.Clock.Now.Date.AddDays(-1);

        return world;
    }

    /// <summary>
    /// Создает и добавляет в мир жилой дом с заданными параметрами.
    /// </summary>
    public static CityBuilding AddHome(
        World world,
        HousingType type = HousingType.Detached,
        int floors = 1,
        double wear = 0,
        bool withHousing = true,
        DateTime? lastWear = null)
    {
        HousingDetails? housing = null;
        if (withHousing)
        {
            housing = new HousingDetails
            {
                Type = type,
                Floors = floors,
                Wear = wear,
                BuiltOn = GameClock.Epoch,
                LastWearUpdate = lastWear ?? world.Clock.Now
            };
        }

        var home = new CityBuilding
        {
            Id = Guid.NewGuid(),
            Kind = BuildingKind.Home,
            Name = "Test Home",
            Housing = housing,
            Capacity = housing?.Capacity ?? 6
        };
        world.City.Buildings.Add(home);
        return home;
    }

    /// <summary>
    /// Создает домохозяйство (семью) и привязывает его к указанному дому.
    /// </summary>
    public static Household AddHousehold(World world, CityBuilding home, int? apartmentNumber = null)
    {
        var hh = new Household
        {
            Id = Guid.NewGuid(),
            HomeId = home.Id,
            ApartmentNumber = apartmentNumber ?? 1,
            MemberIds = new List<Guid>()
        };
        world.City.Households.Add(hh);
        return hh;
    }

    /// <summary>
    /// Создает жителя, добавляет его в домохозяйство и указывает, жив ли он.
    /// </summary>
    public static Resident AddResident(World world, Household household, bool alive = true)
    {
        var r = new Resident
        {
            Id = Guid.NewGuid(),
            HouseholdId = household.Id,
            IsAlive = alive
        };
        world.City.Residents.Add(r);
        household.MemberIds.Add(r.Id);
        return r;
    }
}