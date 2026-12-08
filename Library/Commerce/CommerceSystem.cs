using Library.Finance;
using Library.Models;
using Library.Simulation;

namespace Library.Commerce;

//ежечасный расчёт продаж, расходов и поставок
public sealed class CommerceSystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        var state = world.City.Commerce;
        long hour = world.Clock.ElapsedTicks / TimeSpan.TicksPerHour;
        if (hour <= state.LastProcessedHour) return;
        state.LastProcessedHour = hour;

        var finance = new FinanceService();
        int alive = world.City.Residents.Count(r => r.IsAlive);
        bool changed = false;
        foreach (var facility in state.Facilities.ToArray())
        {
            var building = world.City.Buildings.FirstOrDefault(b => b.Id == facility.BuildingId);
            if (building == null || !facility.Enabled) continue;
            var profile = CommerceCatalog.Get(facility.Type);

            //если товар закончился, пробуем сразу закупить новую партию
            if (facility.Stock <= 0)
            {
                CommerceService.TryRestock(world, facility);
                changed = true;
                continue;
            }

            //число сотрудников повышает эффективность точки
            int workers = world.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == facility.BuildingId);
            double staffFactor = 0.5 + 0.5 * Math.Min(1.0, workers / (double)profile.RequiredStaff);

            //спрос зависит от населения, а для заправки — от числа машин в городе
            double demandFactor = facility.Type == CommerceType.GasStation
                ? 0.5 + 0.5 * Math.Min(1.0, world.City.Vehicles.Count / 10.0)
                : 0.5 + 0.5 * Math.Min(1.0, alive / 20.0);

            int customers = Math.Max(1, (int)Math.Round(profile.BaseCustomersPerHour * demandFactor * staffFactor));
            double wanted = customers * profile.Product.UnitsPerCustomer;
            double sold = Math.Min(facility.Stock, wanted);
            if (sold <= 0) continue;

            facility.Stock -= sold;
            double revenue = sold * profile.Product.Price;
            facility.Revenue += revenue;
            facility.CustomersServed += Math.Max(1, (int)Math.Round(customers * sold / wanted));
            state.TotalRevenue += revenue;
            finance.AddIncome(world.City.Finance, (decimal)revenue, $"Выручка: {building.Name}", world.Clock.Now);

            //расходы на содержание точки
            decimal expense = profile.HourlyExpense;
            if (world.City.Finance.Balance >= expense)
            {
                finance.AddExpense(world.City.Finance, expense, $"Содержание: {building.Name}", world.Clock.Now);
                facility.Expenses += (double)expense;
                state.TotalExpenses += (double)expense;
            }

            CommerceService.AddHistory(state, new CommerceTransaction
            {
                Date = world.Clock.Now,
                FacilityId = facility.Id,
                Kind = "Продажа",
                Amount = revenue,
                Description = $"{building.Name}: продано {sold:F1} {profile.Product.Unit}."
            });
            changed = true;

            //автоматическая закупка при низком остатке
            if (facility.Stock <= facility.StockCapacity * 0.2 && CommerceService.TryRestock(world, facility))
                changed = true;
        }
        if (changed) state.Touch();
    }
}
