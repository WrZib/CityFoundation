
using Library.Finance;
using Library.Models;
using Library.Population;
using Library.Simulation;
using Xunit;

namespace Library.Tests;

public class FinanceSystemTests
{
    [Fact]
    public void Update_ChargesTaxesOnlyFromAliveAdultEmployedResidents()
    {
        var world = new World();
        var finance = world.City.Finance;

        world.City.Residents.Add(new Resident
        {
            BirthDate = new DateTime(1980, 1, 1),
            IsAlive = true,
            Employment = new EmploymentRecord()
        });

        world.City.Residents.Add(new Resident
        {
            BirthDate = new DateTime(2010, 1, 1),
            IsAlive = true,
            Employment = new EmploymentRecord()
        });

        world.City.Residents.Add(new Resident
        {
            BirthDate = new DateTime(1980, 1, 1),
            IsAlive = false,
            Employment = new EmploymentRecord()
        });

        world.City.Residents.Add(new Resident
        {
            BirthDate = new DateTime(1980, 1, 1),
            IsAlive = true,
            Employment = null
        });

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(3));

        Assert.Equal(100m, finance.TotalIncome);
        Assert.Equal(1_000_100m, finance.Balance);
        Assert.Single(finance.Transactions);
        Assert.Equal(TransactionType.Income, finance.Transactions[0].Type);
    }

    [Fact]
    public void Update_ChargesInfrastructureExpenses()
    {
        var world = new World();
        var finance = world.City.Finance;

        world.Roads.Add(new Road());
        world.Parks.Add(new Park());

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(3));

        Assert.Equal(210m, finance.TotalExpenses);
        Assert.Equal(999_790m, finance.Balance);

        Assert.Single(finance.Transactions);
        Assert.Equal(TransactionType.Expense, finance.Transactions[0].Type);
        Assert.Equal(210m, finance.Transactions[0].Amount);
    }

    [Fact]
    public void Update_ProcessesMultipleTaxPeriods()
    {
        var world = new World();
        var finance = world.City.Finance;

        world.City.Residents.Add(new Resident
        {
            BirthDate = new DateTime(1980, 1, 1),
            IsAlive = true,
            Employment = new EmploymentRecord()
        });

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(9));

        Assert.Equal(300m, finance.TotalIncome);
        Assert.Equal(1_000_300m, finance.Balance);
        Assert.Equal(3, finance.Transactions.Count);
    }

    [Fact]
    public void Update_DoesNotChargeTaxesWithoutEligibleResidents()
    {
        var world = new World();
        var finance = world.City.Finance;

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(3));

        Assert.Equal(0m, finance.TotalIncome);
        Assert.Empty(finance.Transactions);
    }

    [Fact]
    public void Update_DoesNotChargeExpensesWithoutInfrastructure()
    {
        var world = new World();
        var finance = world.City.Finance;

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(3));

        Assert.Equal(0m, finance.TotalExpenses);
        Assert.Empty(finance.Transactions);
    }

    [Fact]
    public void Update_ChargesBicyclePathExpenses()
    {
        var world = new World();
        var finance = world.City.Finance;

        world.BicyclePaths.Add(new BicyclePath
        {
            LengthCells = 4,
            WidthCells = 2
        });

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(3));

        Assert.Equal(40m, finance.TotalExpenses);
        Assert.Equal(999_960m, finance.Balance);
    }

    [Fact]
    public void Update_ProcessesMultipleExpensePeriods()
    {
        var world = new World();
        var finance = world.City.Finance;

        world.Roads.Add(new Road());

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(9));

        Assert.Equal(30m, finance.TotalExpenses);
        Assert.Equal(999_970m, finance.Balance);
        Assert.Equal(3, finance.Transactions.Count);
    }

    [Fact]
    public void Update_ProcessesIncomeAndExpensesSeparately()
    {
        var world = new World();
        var finance = world.City.Finance;

        world.City.Residents.Add(new Resident
        {
            BirthDate = new DateTime(1980, 1, 1),
            IsAlive = true,
            Employment = new EmploymentRecord()
        });

        world.Roads.Add(new Road());

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(3));

        Assert.Equal(100m, finance.TotalIncome);
        Assert.Equal(10m, finance.TotalExpenses);
        Assert.Equal(1_000_090m, finance.Balance);
        Assert.Equal(2, finance.Transactions.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Update_IgnoresNonPositiveTimeStep(int days)
    {
        var world = new World();
        var finance = world.City.Finance;

        var system = new FinanceSystem();
        system.Update(world, TimeSpan.FromDays(days));

        Assert.Equal(0m, finance.TotalIncome);
        Assert.Equal(0m, finance.TotalExpenses);
        Assert.Empty(finance.Transactions);
        Assert.Equal(DateTime.MinValue, finance.LastProcessedDate);
    }
}
