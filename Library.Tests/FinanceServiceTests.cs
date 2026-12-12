
using Library.Finance;
using Xunit;

namespace Library.Tests;

public class FinanceServiceTests
{
    [Fact]
    public void AddIncome_IncreasesBalanceAndTotalIncome()
    {
        var finance = new FinanceState();
        var service = new FinanceService();
        var date = new DateTime(2000, 1, 3);

        service.AddIncome(finance, 500m, "Налог", date);

        Assert.Equal(1_000_500m, finance.Balance);
        Assert.Equal(500m, finance.TotalIncome);
        Assert.Single(finance.Transactions);

        var transaction = finance.Transactions[0];

        Assert.Equal(500m, transaction.Amount);
        Assert.Equal("Налог", transaction.Description);
        Assert.Equal(TransactionType.Income, transaction.Type);
        Assert.Equal(date, transaction.Date);
    }

    [Fact]
    public void AddExpense_DecreasesBalanceAndIncreasesTotalExpenses()
    {
        var finance = new FinanceState();
        var service = new FinanceService();
        var date = new DateTime(2000, 1, 3);

        service.AddExpense(finance, 300m, "Содержание дорог", date);

        Assert.Equal(999_700m, finance.Balance);
        Assert.Equal(300m, finance.TotalExpenses);
        Assert.Single(finance.Transactions);

        var transaction = finance.Transactions[0];

        Assert.Equal(300m, transaction.Amount);
        Assert.Equal("Содержание дорог", transaction.Description);
        Assert.Equal(TransactionType.Expense, transaction.Type);
        Assert.Equal(date, transaction.Date);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void AddIncome_RejectsInvalidAmount(decimal amount)
    {
        var finance = new FinanceState();
        var service = new FinanceService();

        Assert.Throws<ArgumentException>(() =>
            service.AddIncome(finance, amount, "Налог", DateTime.Now));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void AddExpense_RejectsInvalidAmount(decimal amount)
    {
        var finance = new FinanceState();
        var service = new FinanceService();

        Assert.Throws<ArgumentException>(() =>
            service.AddExpense(finance, amount, "Расход", DateTime.Now));
    }

    [Fact]
    public void AddIncome_RejectsEmptyDescription()
    {
        var finance = new FinanceState();
        var service = new FinanceService();

        Assert.Throws<ArgumentException>(() =>
            service.AddIncome(finance, 100m, "", DateTime.Now));
    }

    [Fact]
    public void AddExpense_RejectsEmptyDescription()
    {
        var finance = new FinanceState();
        var service = new FinanceService();

        Assert.Throws<ArgumentException>(() =>
            service.AddExpense(finance, 100m, " ", DateTime.Now));
    }
}
