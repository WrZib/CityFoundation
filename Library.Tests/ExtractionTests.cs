using System;
using Xunit;
using Library.Mining;
using Library.Models;

namespace Library.Tests;

public class ExtractionTests
{
    private static ResourceDeposit Deposit(int id, ResourceType type, double remaining, double richness) =>
        new ResourceDeposit
        {
            Id = id,
            Type = type,
            CenterX = 0,
            CenterY = 0,
            RadiusCells = 5,
            AreaCells = 100,
            TotalAmount = remaining * 2,
            RemainingAmount = remaining,
            Richness = richness,
            DepthMeters = 50,
            ShapeSeed = 1,
            SizeMeters = 100
        };

  

    [Fact]
    public void SimulateDay_ReturnsZero_WhenDepositEmpty()
    {
        var deposit = Deposit(1, ResourceType.Iron, 0, 0.8);
        var site = new ExtractionSite(Guid.NewGuid(), 1, 0, 0, ResourceType.Iron, 50) { IsActive = true };

        Assert.Equal(0, site.SimulateDay(deposit, 10));
    }

    [Fact]
    public void SimulateDay_ReturnsZero_WhenInactive()
    {
        var deposit = Deposit(1, ResourceType.Oil, 1000, 0.8);
        var site = new ExtractionSite(Guid.NewGuid(), 1, 0, 0, ResourceType.Oil, 50) { IsActive = false };

        Assert.Equal(0, site.SimulateDay(deposit, 10));
    }
    
}