using System;
using Xunit;
using Library.Mining;
using Library.Models;

namespace Library.Tests;

public class ExtractionTests
{
    private ResourceDeposit CreateTestDeposit(int id, ResourceType type, double remainingAmount, double richness)
    {
        // Создаем тестовое месторождение через конструктор по умолчанию
        // и устанавливаем свойства вручную
        return new ResourceDeposit
        {
            Id = id,
            Type = type,
            CenterX = 0,
            CenterY = 0,
            RadiusCells = 5,
            AreaCells = 100,
            TotalAmount = remainingAmount * 2,
            RemainingAmount = remainingAmount,
            Richness = richness,
            DepthMeters = 50.0,
            ShapeSeed = 42,
            SizeMeters = 100.0
        };
    }

    [Fact]
    public void SimulateDay_ShouldExtractResources_WhenActive()
    {
        var deposit = CreateTestDeposit(1, ResourceType.Coal, 1000.0, 0.8);
        var site = new ExtractionSite(
            Guid.NewGuid(), 1, 0, 0, ResourceType.Coal, 50
        )
        { IsActive = true };

        double extracted = site.SimulateDay(deposit, 10);

        Assert.True(extracted > 0);
        Assert.Equal(1000.0 - extracted, deposit.RemainingAmount);
        Assert.Equal(extracted, site.TotalExtracted);
    }

    [Fact]
    public void SimulateDay_ShouldReturnZero_IfDepositEmpty()
    {
        var deposit = CreateTestDeposit(1, ResourceType.Iron, 0.0, 0.8);
        var site = new ExtractionSite(
            Guid.NewGuid(), 1, 0, 0, ResourceType.Iron, 50
        )
        { IsActive = true };

        Assert.Equal(0, site.SimulateDay(deposit, 10));
    }

    [Fact]
    public void SimulateDay_ShouldReturnZero_IfInactive()
    {
        var deposit = CreateTestDeposit(1, ResourceType.Oil, 1000.0, 0.8);
        var site = new ExtractionSite(
            Guid.NewGuid(), 1, 0, 0, ResourceType.Oil, 50
        )
        { IsActive = false };

        Assert.Equal(0, site.SimulateDay(deposit, 10));
    }

    [Fact]
    public void Storage_ShouldPreventOverflow()
    {
        var storage = new ResourceStorage { MaxCapacity = 100 };

        Assert.True(storage.AddResource(ResourceType.Coal, 80));
        Assert.False(storage.AddResource(ResourceType.Iron, 30));
        Assert.Equal(80, storage.GetCurrentStock(ResourceType.Coal));
        Assert.Equal(0, storage.GetCurrentStock(ResourceType.Iron));
    }
}