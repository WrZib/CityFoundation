
namespace Library.Finance;

/// <summary>
/// Финансовая статистика за определённый период.
/// </summary>
public sealed class FinancePeriod
{
    // Начало отчётного месяца.
    public DateTime Date { get; set; }

    // Доходы за месяц.
    public decimal Income { get; set; }

    // Расходы за месяц.
    public decimal Expenses { get; set; }

    // Финансовый результат за месяц.
    public decimal Result => Income - Expenses;
}
