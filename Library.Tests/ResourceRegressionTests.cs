using System.IO;
using Library.Generation;
using Library.Models;
using Library.Persistence;
using Xunit;

namespace Library.Tests;

public class ResourceRegressionTests
{
    [Fact]
    public void LargeWaterAreaDoesNotOverflowAndCanBeSaved()
    {
        var world = TestWorld.Create(false);
        new ResourceGenerator(42).Generate(world);
        var water = Assert.Single(world.ResourceDeposits, d => d.Type == ResourceType.Water);
        double expected = world.TotalCellWidth * (double)world.TotalCellHeight * 5000;
        Assert.True(expected > int.MaxValue);
        Assert.Equal(expected, water.TotalAmount); Assert.Equal(expected, water.RemainingAmount);
        string path = Path.Combine(Path.GetTempPath(), "CityWater-" + Guid.NewGuid().ToString("N") + ".sav");
        try { new WorldSaveService().Save(world, path); Assert.Equal(expected, new WorldSaveService().Load(path).ResourceDeposits.Single().TotalAmount); }
        finally { File.Delete(path); }
    }
}
