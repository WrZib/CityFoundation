
using Library.Finance;
using Library.Models;
using Library.Persistence;
using Xunit;

namespace Library.Tests;

public class NatureFinancePersistenceTests
{
    [Fact]
    public void SaveAndLoad_PreservesAllNatureObjects()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        service.PlacePark(90, 90, 3, 3);
        service.PlaceBicyclePath(95, 90, 3, 1, true);
        service.PlaceGreenery(90, 95, 3, 3);
        service.PlacePond(95, 95, 3, 3, 2);

        service.PlaceTree(100, 100, TreeModelType.Spruce);
        service.PlaceTree(102, 100, TreeModelType.Deciduous);
        service.PlaceTree(104, 100, TreeModelType.Poplar);

        using var temporarySave = new TemporarySave();

        var saveService = new WorldSaveService();

        saveService.Save(world, temporarySave.Path);

        var loadedWorld = saveService.Load(temporarySave.Path);

        Assert.Single(loadedWorld.Parks);
        Assert.Single(loadedWorld.BicyclePaths);
        Assert.Single(loadedWorld.GreeneryAreas);
        Assert.Single(loadedWorld.Ponds);
        Assert.Equal(3, loadedWorld.PlacedTrees.Count);

        var park = Assert.Single(loadedWorld.Parks);
        Assert.Equal(90, park.X);
        Assert.Equal(90, park.Y);
        Assert.Equal(3, park.Width);
        Assert.Equal(3, park.Height);

        var path = Assert.Single(loadedWorld.BicyclePaths);
        Assert.Equal(95, path.X);
        Assert.Equal(90, path.Y);
        Assert.Equal(3, path.LengthCells);
        Assert.Equal(1, path.WidthCells);
        Assert.True(path.IsHorizontal);

        var greenery = Assert.Single(loadedWorld.GreeneryAreas);
        Assert.Equal(90, greenery.X);
        Assert.Equal(95, greenery.Y);

        var pond = Assert.Single(loadedWorld.Ponds);
        Assert.Equal(95, pond.X);
        Assert.Equal(95, pond.Y);
        Assert.Equal(2, pond.DepthMeters);

        Assert.Contains(
            loadedWorld.PlacedTrees,
            tree => tree.X == 100 &&
                    tree.Y == 100 &&
                    tree.Type == TreeModelType.Spruce);

        Assert.Contains(
            loadedWorld.PlacedTrees,
            tree => tree.X == 102 &&
                    tree.Y == 100 &&
                    tree.Type == TreeModelType.Deciduous);

        Assert.Contains(
            loadedWorld.PlacedTrees,
            tree => tree.X == 104 &&
                    tree.Y == 100 &&
                    tree.Type == TreeModelType.Poplar);
    }

    [Fact]
    public void SaveAndLoad_PreservesFinanceState()
    {
        var world = TestWorld.Create();

        var finance = world.City.Finance;

        finance.Balance = 850_000m;
        finance.TotalIncome = 150_000m;
        finance.TotalExpenses = 300_000m;
        finance.ResidentMonthlyTax = 125m;

        finance.LastProcessedDate = new DateTime(2026, 12, 10);
        finance.LastTaxDate = new DateTime(2026, 12, 9);
        finance.LastExpenseDate = new DateTime(2026, 12, 8);

        finance.Transactions.Add(new FinancialTransaction
        {
            Date = new DateTime(2026, 12, 9),
            Description = "Налоговые поступления",
            Type = TransactionType.Income,
            Amount = 150_000m
        });

        finance.Transactions.Add(new FinancialTransaction
        {
            Date = new DateTime(2026, 12, 8),
            Description = "Содержание инфраструктуры",
            Type = TransactionType.Expense,
            Amount = 300_000m
        });

        using var temporarySave = new TemporarySave();

        var saveService = new WorldSaveService();

        saveService.Save(world, temporarySave.Path);

        var loadedWorld = saveService.Load(temporarySave.Path);

        var loadedFinance = loadedWorld.City.Finance;

        Assert.Equal(850_000m, loadedFinance.Balance);
        Assert.Equal(150_000m, loadedFinance.TotalIncome);
        Assert.Equal(300_000m, loadedFinance.TotalExpenses);
        Assert.Equal(125m, loadedFinance.ResidentMonthlyTax);

        Assert.Equal(
            finance.LastProcessedDate,
            loadedFinance.LastProcessedDate);

        Assert.Equal(
            finance.LastTaxDate,
            loadedFinance.LastTaxDate);

        Assert.Equal(
            finance.LastExpenseDate,
            loadedFinance.LastExpenseDate);

        Assert.Equal(2, loadedFinance.Transactions.Count);

        var income = loadedFinance.Transactions
            .Single(t => t.Type == TransactionType.Income);

        Assert.Equal("Налоговые поступления", income.Description);
        Assert.Equal(150_000m, income.Amount);

        var expense = loadedFinance.Transactions
            .Single(t => t.Type == TransactionType.Expense);

        Assert.Equal("Содержание инфраструктуры", expense.Description);
        Assert.Equal(300_000m, expense.Amount);
    }

    [Fact]
    public void SaveAndLoad_PreservesNatureAndFinanceTogether()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        service.PlacePark(90, 90, 3, 3);
        service.PlaceTree(100, 100, TreeModelType.Spruce);
        service.PlacePond(95, 95, 3, 3, 2);

        world.City.Finance.Balance = 750_000m;
        world.City.Finance.TotalIncome = 50_000m;
        world.City.Finance.TotalExpenses = 300_000m;

        using var temporarySave = new TemporarySave();

        var saveService = new WorldSaveService();

        saveService.Save(world, temporarySave.Path);

        var loadedWorld = saveService.Load(temporarySave.Path);

        Assert.Single(loadedWorld.Parks);
        Assert.Single(loadedWorld.PlacedTrees);
        Assert.Single(loadedWorld.Ponds);

        Assert.Equal(750_000m, loadedWorld.City.Finance.Balance);
        Assert.Equal(50_000m, loadedWorld.City.Finance.TotalIncome);
        Assert.Equal(300_000m, loadedWorld.City.Finance.TotalExpenses);
    }

    private sealed class TemporarySave : IDisposable
    {
        public string Path { get; }

        public TemporarySave()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"NatureFinance-{Guid.NewGuid():N}.sav");
        }
        public void Dispose()
        {
            if (System.IO.File.Exists(Path))
                System.IO.File.Delete(Path);
        }
    }
}
