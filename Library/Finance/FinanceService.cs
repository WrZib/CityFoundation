
namespace Library.Finance;

/// <summary>
/// Сервис управления городским бюджетом.
/// </summary>
public sealed class FinanceService
{
    /// <summary>
    /// Добавляет поступление в городской бюджет.
    /// </summary>
    public void AddIncome(
        FinanceState finance,
        decimal amount,
        string description,
        DateTime date)
    {
        if (amount <= 0)
            throw new ArgumentException("Сумма поступления должна быть положительной.");

        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("Необходимо указать описание операции.");

        finance.Balance += amount;
        finance.TotalIncome += amount;

        finance.Transactions.Add(new FinancialTransaction
        {
            Date = date,
            Description = description,
            Type = TransactionType.Income,
            Amount = amount
        });
    }

    /// <summary>
    /// Списывает деньги из городского бюджета.
    /// </summary>
    public void AddExpense(
        FinanceState finance,
        decimal amount,
        string description,
        DateTime date)
    {
        if (amount <= 0)
            throw new ArgumentException("Сумма расхода должна быть положительной.");

        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("Необходимо указать описание операции.");

        finance.Balance -= amount;
        finance.TotalExpenses += amount;

        finance.Transactions.Add(new FinancialTransaction
        {
            Date = date,
            Description = description,
            Type = TransactionType.Expense,
            Amount = amount
        });
    }
}
