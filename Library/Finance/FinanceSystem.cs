using Library.Population;
using Library.Models;
using Library.Simulation;

namespace Library.Finance;

/// <summary>
/// Система обновления финансов города.
/// </summary>
public sealed class FinanceSystem : ISimulationSystem
{
    private readonly FinanceService financeService = new();
    private static decimal CalculateInfrastructureExpenses(World world)
    {
        decimal total = 0;

        // Содержание зданий.
        foreach (var building in world.City.Buildings)
        {
            total += building.Kind switch
            {
                BuildingKind.Home => 100m,
                BuildingKind.Workplace => 200m,
                BuildingKind.School => 500m,
                BuildingKind.College => 700m,
                BuildingKind.University => 1000m,
                BuildingKind.BusStop => 100m,
                BuildingKind.TransitControlCenter => 1000m,
                BuildingKind.Airport => 5000m,
                BuildingKind.Seaport => 3000m,
                _ => 0m
            };
        }

        // Содержание дорог.
        total += world.Roads.Count * 10m;

        // Содержание парков.
        total += world.Parks.Count * 200m;

        // Содержание велодорожек.
        foreach (var path in world.BicyclePaths)
        {
            total += path.LengthCells * path.WidthCells * 5m;
        }
        return total;
    }

    public void Update(World world, TimeSpan gameTimeStep)
    {
        if (world?.City?.Finance == null || gameTimeStep <= TimeSpan.Zero)
            return;

        var city = world.City;
        var finance = city.Finance;

        // Инициализируем игровую дату.
        if (finance.LastProcessedDate == DateTime.MinValue)
            finance.LastProcessedDate = GameClock.Epoch;

        DateTime previousDate = finance.LastProcessedDate;
        DateTime currentDate = previousDate.Add(gameTimeStep);

        // Инициализируем даты начислений.
        if (finance.LastTaxDate == DateTime.MinValue)
            finance.LastTaxDate = previousDate;

        if (finance.LastExpenseDate == DateTime.MinValue)
            finance.LastExpenseDate = previousDate;

        // Начисляем налоги каждые 3 игровых дня.
        while (finance.LastTaxDate.AddDays(3) <= currentDate)
        {
            DateTime taxDate = finance.LastTaxDate.AddDays(3);

            int workingResidents = city.Residents.Count(resident =>
                resident.IsAlive &&
                resident.AgeAt(taxDate) >= 18 &&
                resident.Employment != null);

            decimal tax = workingResidents *
                finance.ResidentMonthlyTax;

            if (tax > 0)
            {
                financeService.AddIncome(
                    finance,
                    tax,
                    "Налог с работающих жителей",
                    taxDate);
            }

            finance.LastTaxDate = taxDate;
        }

        // Списываем расходы каждые 3 игровых дня.
        while (finance.LastExpenseDate.AddDays(3) <= currentDate)
        {
            DateTime expenseDate = finance.LastExpenseDate.AddDays(3);

            decimal expenses = CalculateInfrastructureExpenses(world);

            if (expenses > 0)
            {
                financeService.AddExpense(
                    finance,
                    expenses,
                    "Содержание городской инфраструктуры",
                    expenseDate);
            }

            finance.LastExpenseDate = expenseDate;
        }

        finance.LastProcessedDate = currentDate;
    }
}
