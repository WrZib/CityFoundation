using System.IO;
using Library.Industry;
using Library.Models;
using Library.Persistence;
using Library.Population;
using Xunit;

namespace Library.Tests;

public sealed class WoodworkingTests
{
    // Проверяет производство из общего запаса, остановку при износе и продолжение цикла после загрузки и ремонта.
    [Fact]
    public void ComplexUsesSharedWoodAndResumesItsSavedCycleAfterRepair()
    {
        var city = new TestCity();
        var world = city.World;
        var building = WoodworkingSystem.Place(world, new(18, 11));
        var complex = WoodworkingSystem.Find(world, building.Id)!;
        var engine = city.Engine();
        engine.AdvanceGameTime(TimeSpan.FromMinutes(1));
        Assert.Equal(0, complex.Boards);
        Assert.False(complex.CycleStarted);

        var stock = world.ExtractionSystem!.Storage;
        Assert.True(stock.AddResource(ResourceType.Wood, 100));
        engine.AdvanceGameTime(TimeSpan.FromMinutes(5));
        Assert.Equal(500, complex.Boards);
        Assert.Equal(0, stock.GetCurrentStock(ResourceType.Wood));
        Assert.Equal(0, complex.Fences);
        engine.AdvanceGameTime(TimeSpan.FromMinutes(2));
        Assert.Equal((1L, 1L, 0L), (complex.Fences, complex.Benches, complex.Sofas));
        Assert.Equal(480, complex.Boards);

        complex.Wear = 100;
        engine.AdvanceGameTime(TimeSpan.FromMinutes(1));
        Assert.Equal(0, complex.Sofas);
        string file = Path.Combine(Path.GetTempPath(), $"woodworking-{Guid.NewGuid():N}.sav");
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, file);
            var loaded = saves.Load(file);
            var restored = WoodworkingSystem.Find(loaded, building.Id)!;
            Assert.Equal(480, restored.Boards);
            Assert.Equal(100, restored.Wear);
            WoodworkingSystem.Repair(loaded, building.Id);
            var newEngine = Library.Simulation.CitySimulation.Create(loaded);
            newEngine.AdvanceGameTime(TimeSpan.FromMinutes(2));
            Assert.Equal((2L, 1L, 1L), (restored.Fences, restored.Benches, restored.Sofas));
            Assert.Equal(452, restored.Boards);
            Assert.True(restored.Wear < 100);
            new CityBuildingService().Remove(loaded, building.Id);
            Assert.Null(WoodworkingSystem.Find(loaded, building.Id));
        }
        finally { File.Delete(file); }
    }
}
