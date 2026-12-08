using Library.Finance;
using Library.Models;
using Library.Population;

namespace Library.Commerce;

//сервис управления коммерческими объектами
public sealed class CommerceService
{
    internal const int FacilityLimit = 128;
    internal const int HistoryLimit = 200;

    //строит коммерческий объект в выбранной клетке
    public CommercialFacility Place(World world, RoadCell cell, CommerceType type)
    {
        var profile = CommerceCatalog.Get(type);
        var state = world.City.Commerce;
        if (state.Facilities.Count >= FacilityLimit)
            throw new InvalidOperationException("Достигнут лимит коммерческих объектов.");
        var name = $"{profile.Title} {world.City.Buildings.Count + 1}";
        var building = new CityBuildingService().Place(world, cell, KindFor(type), name);
        var facility = new CommercialFacility
        {
            Id = world.City.NewId(),
            BuildingId = building.Id,
            Type = type,
            Stock = profile.StockCapacity * 0.5,
            StockCapacity = profile.StockCapacity,
            Enabled = true
        };
        state.Facilities.Add(facility);
        state.Touch();
        world.City.Log(world.Clock.Now, $"Открыто: {name}.");
        return facility;
    }

    //сопоставляет вид точки с типом здания
    public static BuildingKind KindFor(CommerceType type) => type switch
    {
        CommerceType.Shop => BuildingKind.Shop,
        CommerceType.Cafe => BuildingKind.Cafe,
        CommerceType.GasStation => BuildingKind.GasStation,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    //ищет точку по зданию
    public static CommercialFacility? Find(World world, Guid buildingId) =>
        world.City.Commerce.Facilities.FirstOrDefault(f => f.BuildingId == buildingId);

    //возвращает точку или сообщает, что она снесена
    public static CommercialFacility Get(World world, Guid buildingId) =>
        Find(world, buildingId) ?? throw new InvalidOperationException("Коммерческая точка снесена или недоступна.");

    //включает или останавливает работу точки
    public void SetEnabled(World world, Guid buildingId, bool enabled)
    {
        var facility = Get(world, buildingId);
        if (facility.Enabled == enabled) return;
        facility.Enabled = enabled;
        world.City.Commerce.Touch();
    }

    //закупает товар на склад до полного объёма за счёт городского бюджета
    public void Restock(World world, Guid buildingId)
    {
        var facility = Get(world, buildingId);
        if (facility.StockCapacity - facility.Stock <= 0.0001) return;
        if (!TryRestock(world, facility))
            throw new InvalidOperationException("Недостаточно средств для закупки товара.");
    }

    //пытается пополнить склад, возвращает true при успешной закупке
    internal static bool TryRestock(World world, CommercialFacility facility)
    {
        var profile = CommerceCatalog.Get(facility.Type);
        double need = facility.StockCapacity - facility.Stock;
        if (need <= 0.0001) return false;
        decimal cost = (decimal)(need * profile.Product.PurchasePrice);
        if (cost <= 0 || world.City.Finance.Balance < cost) return false;
        new FinanceService().AddExpense(world.City.Finance, cost,
            $"Закупка товара: {profile.Title}", world.Clock.Now);
        facility.Stock = facility.StockCapacity;
        facility.Expenses += (double)cost;
        var state = world.City.Commerce;
        state.TotalExpenses += (double)cost;
        AddHistory(state, new CommerceTransaction
        {
            Date = world.Clock.Now,
            FacilityId = facility.Id,
            Kind = "Закупка",
            Amount = -(double)cost,
            Description = $"Закуплено {need:F1} {profile.Product.Unit}."
        });
        return true;
    }

    //удаляет данные точки при сносе здания
    internal static void Remove(World world, Guid buildingId)
    {
        var state = world.City.Commerce;
        if (state.Facilities.RemoveAll(f => f.BuildingId == buildingId) > 0) state.Touch();
    }

    //добавляет запись в историю и ограничивает её размер
    internal static void AddHistory(CommerceState state, CommerceTransaction transaction)
    {
        state.History.Add(transaction);
        if (state.History.Count > HistoryLimit) state.History.RemoveRange(0, state.History.Count - HistoryLimit);
    }

    //формирует список точек для окон и тестов
    public static IReadOnlyList<CommerceFacilitySummary> Describe(World world)
    {
        var state = world.City.Commerce;
        return state.Facilities.Select(f =>
        {
            var building = world.City.Buildings.FirstOrDefault(b => b.Id == f.BuildingId);
            int workers = world.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == f.BuildingId);
            return new CommerceFacilitySummary(f.BuildingId, building?.Name ?? "Здание удалено", f.Type,
                CommerceCatalog.TypeTitle(f.Type), building?.Cell ?? default, f.Stock, f.StockCapacity,
                f.Revenue, f.Expenses, f.CustomersServed, f.Enabled, workers);
        }).ToArray();
    }
}
