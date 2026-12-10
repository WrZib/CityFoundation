
namespace Library.Finance;

/// <summary>
/// Финансовое состояние городского бюджета.
/// </summary>
public sealed class FinanceState
{
    // Текущий баланс городского бюджета.
    public decimal Balance { get; set; } = 1_000_000m;

    // Общая сумма поступлений.
    public decimal TotalIncome { get; set; }

    // Общая сумма расходов.
    public decimal TotalExpenses { get; set; }

    // Дата последнего финансового расчёта.
    public DateTime LastProcessedDate { get; set; }

    // История финансовых операций.
    public List<FinancialTransaction> Transactions { get; set; } = new();
    // Налог с одного работающего жителя за игровой месяц.
    public decimal ResidentMonthlyTax { get; set; } = 100m;

    // День последнего начисления налогов.
    public DateTime LastTaxDate { get; set; } = DateTime.MinValue;

    // Ежемесячные расходы на содержание города.
    public decimal InfrastructureMonthlyCost { get; set; } = 5000m;

    // Дата последнего списания расходов.
    public DateTime LastExpenseDate { get; set; } = DateTime.MinValue;

    // Финансовый результат города.
    public decimal BalanceResult => TotalIncome - TotalExpenses;

    // Проверка профицита бюджета.
    public bool IsSurplus => BalanceResult > 0;

    // Проверка дефицита бюджета.
    public bool IsDeficit => BalanceResult < 0;

    // История финансовых показателей по месяцам.
    public List<FinancePeriod> Periods { get; set; } = new();
}

/// <summary>
/// Финансовая операция городского бюджета.
/// </summary>
public sealed class FinancialTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTime Date { get; set; }

    public string Description { get; set; } = "";

    public TransactionType Type { get; set; }

    public decimal Amount { get; set; }
}

public enum TransactionType
{
    Income,
    Expense
}
