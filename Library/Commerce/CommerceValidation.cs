using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Commerce;

//проверка корректности данных коммерции при сохранении и загрузке
internal static class CommerceValidation
{
    internal static void Validate(World world, IReadOnlyDictionary<Guid, CityBuilding> buildings)
    {
        var state = world.City.Commerce;
        if (state == null || state.Facilities == null || state.History == null ||
            state.Facilities.Count > CommerceService.FacilityLimit || state.History.Count > CommerceService.HistoryLimit ||
            state.LastProcessedHour < 0 || state.LastProcessedHour > world.Clock.ElapsedTicks / TimeSpan.TicksPerHour ||
            !ValidNumber(state.TotalRevenue) || !ValidNumber(state.TotalExpenses))
            throw Invalid("Некорректное состояние модуля.");

        var ids = new HashSet<Guid>();
        var usedBuildings = new HashSet<Guid>();
        foreach (var facility in state.Facilities)
        {
            if (facility == null || facility.Id == Guid.Empty || !ids.Add(facility.Id) || !usedBuildings.Add(facility.BuildingId) ||
                !Enum.IsDefined(facility.Type) || !buildings.TryGetValue(facility.BuildingId, out var building) ||
                building.Kind != CommerceService.KindFor(facility.Type) ||
                facility.StockCapacity <= 0 || facility.StockCapacity > 1_000_000 ||
                !ValidNumber(facility.Stock) || facility.Stock > facility.StockCapacity + 0.001 ||
                !ValidNumber(facility.Revenue) || !ValidNumber(facility.Expenses) || facility.CustomersServed < 0)
                throw Invalid("Некорректные данные коммерческой точки.");
        }

        foreach (var item in state.History)
        {
            if (item == null || item.FacilityId == Guid.Empty || string.IsNullOrWhiteSpace(item.Kind) || item.Kind.Length > 100 ||
                string.IsNullOrWhiteSpace(item.Description) || item.Description.Length > 350 ||
                !double.IsFinite(item.Amount) || item.Date < GameClock.Epoch || item.Date > world.Clock.Now.AddDays(1))
                throw Invalid("Некорректная запись истории.");
        }
    }

    private static bool ValidNumber(double value) => double.IsFinite(value) && value >= 0;
    private static InvalidDataException Invalid(string message) => new("Коммерция. " + message);
}
