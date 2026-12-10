
using Library.Models;
using Library.Simulation;

namespace Library.Finance;

/// <summary>
/// Система обновления финансов города.
/// </summary>
public sealed class FinanceSystem : ISimulationSystem
{
    private readonly FinanceService financeService = new();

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

        DateTime monthDate = new DateTime(
            previousDate.Year,
            previousDate.Month,
            1).AddMonths(1);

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

        // Обрабатываем каждый наступивший месяц.
        while (monthDate <= currentDate)
        {
            DateTime previousMonth = monthDate.AddMonths(-1);

            // Формируем отчёт за завершившийся месяц.
            bool periodExists = finance.Periods.Any(period =>
                period.Date.Year == previousMonth.Year &&
                period.Date.Month == previousMonth.Month);

            if (!periodExists)
            {
                var monthlyTransactions = finance.Transactions
                    .Where(transaction =>
                        transaction.Date.Year == previousMonth.Year &&
                        transaction.Date.Month == previousMonth.Month);

                finance.Periods.Add(new FinancePeriod
                {
                    Date = previousMonth,
                    Income = monthlyTransactions
                        .Where(transaction =>
                            transaction.Type == TransactionType.Income)
                        .Sum(transaction => transaction.Amount),

                    Expenses = monthlyTransactions
                        .Where(transaction =>
                            transaction.Type == TransactionType.Expense)
                        .Sum(transaction => transaction.Amount)
                });
            }

            // Списываем расходы за новый месяц.
            if (finance.LastExpenseDate.Year != monthDate.Year ||
                finance.LastExpenseDate.Month != monthDate.Month)
            {
                if (finance.InfrastructureMonthlyCost > 0)
                {
                    financeService.AddExpense(
                        finance,
                        finance.InfrastructureMonthlyCost,
                        "Содержание городской инфраструктуры",
                        monthDate);
                }

                finance.LastExpenseDate = monthDate;
            }

            monthDate = monthDate.AddMonths(1);
        }

        finance.LastProcessedDate = currentDate;
    }
}
