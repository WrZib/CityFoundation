using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using CityFoundation.ViewModels;
using Library.Models;
using Library.Persistence;
using Library.Personnel;
using Library.Simulation;
using Library.Textile;
using Xunit;

namespace Library.Tests;

public class ModulePersistenceTests
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void HistoricalCitySectionsWithoutNewFieldsLoadAsEmptyModules(int version, bool waterSection)
    {
        string path = TempPath();
        try
        {
            WriteLegacy(path, version, waterSection, "{}");
            var world = new WorldSaveService().Load(path);
            Assert.Empty(world.City.Personnel.Organizations);
            Assert.Empty(world.City.Textile.Factories);
            Assert.Empty(world.City.Residents);
            Assert.Equal(1, world.Clock.Speed);
            Assert.Equal(TerrainType.Water, world.GetCell(1023, 1023)!.Value.Terrain);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SavePreservesPersonnelMachineStateAndBothReservedAndOperatingOrders()
    {
        var t = new TestTextile();
        var world = t.World;
        t.Hire(t.City.Father, JobRole.Spinner);
        t.SetAtWork(t.City.Father);
        var workshop = t.Factory.Workshops.Single(w => w.Stage == TextileStage.Weaving);
        var line = Assert.Single(workshop.Lines);
        new TextileFactoryService().SetMachineEnabled(world, t.Id, line.Id, Assert.Single(line.Machines).Id, false);
        t.Supply(MaterialKind.Cotton, 10);
        var running = t.Queue("cotton-yarn", 2, 2);
        var reserved = t.Queue("cotton-yarn", 1);
        t.Minute();
        Assert.Equal(OrderStatus.Running, running.Status);
        Assert.NotEmpty(reserved.Batch.Allocation);

        string path = TempPath();
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, path);
            var loaded = saves.Load(path);
            Assert.Equal(JsonSerializer.Serialize(world.City), JsonSerializer.Serialize(loaded.City));
            var restored = TextileFactoryService.Get(loaded, t.Id);
            var person = loaded.City.Residents.Single(r => r.Id == t.City.Father.Id);
            Assert.Equal(EmploymentSource.Manual, person.Employment!.Source);
            Assert.Equal(t.City.Father.Employment!.StaffPositionId, person.Employment.StaffPositionId);
            Assert.False(Assert.Single(Assert.Single(restored.Workshops.Single(w => w.Stage == TextileStage.Weaving).Lines).Machines).Enabled);
            Assert.Equal(2, WarehouseService.Reserved(restored.Warehouse, MaterialKind.Cotton));

            var vm = new MainViewModel();
            vm.Attach(saves.Load(path));
            var first = vm.World;
            vm.Attach(saves.Load(path));
            Assert.NotSame(first, vm.World);
            Assert.Single(vm.World!.City.Textile.Factories);
            Assert.Equal(12, vm.World.City.Personnel.Positions.Count);

            CitySimulation.Create(world).AdvanceGameTime(TimeSpan.FromMinutes(15));
            CitySimulation.Create(loaded).AdvanceGameTime(TimeSpan.FromMinutes(15));
            Assert.Equal(JsonSerializer.Serialize(world.City), JsonSerializer.Serialize(loaded.City));
            Assert.Equal(3, WarehouseService.Available(restored.Warehouse, MaterialKind.Yarn));
            Assert.Equal(6, restored.Totals.Consumed[MaterialKind.Cotton]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void PendingOutputAfterLoadPostsOnceAndDoesNotChargeInputAgain()
    {
        var t = new TestTextile();
        var world = t.World;
        t.Hire(t.City.Father, JobRole.Spinner);
        t.SetAtWork(t.City.Father);
        t.Factory.Warehouse.YarnCapacity = 2;
        t.Supply(MaterialKind.Cotton, 6);
        t.Queue("cotton-yarn", 1);
        t.Minute(3);
        var waiting = t.Queue("cotton-yarn", 2);
        t.Minute(6);
        Assert.Equal(OrderStatus.WaitingStorage, waiting.Status);

        string path = TempPath();
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, path);
            var loaded = saves.Load(path);
            var factory = TextileFactoryService.Get(loaded, t.Id);
            var savedOrder = factory.Orders.Single(o => o.Id == waiting.Id);
            Assert.Equal(OrderStatus.WaitingStorage, savedOrder.Status);
            Assert.Equal(savedOrder.RequiredWork, savedOrder.Batch.WorkDone);
            Assert.Equal(0, savedOrder.Batch.PostedOutput);
            WarehouseService.Withdraw(loaded, t.Id, MaterialKind.Yarn, 1);
            var engine = CitySimulation.Create(loaded);
            engine.AdvanceGameTime(TimeSpan.FromMinutes(3));
            Assert.Equal(OrderStatus.Completed, savedOrder.Status);
            Assert.Equal(2, WarehouseService.Available(factory.Warehouse, MaterialKind.Yarn));
            Assert.Equal(6, factory.Totals.Consumed[MaterialKind.Cotton]);
            Assert.Equal(3, factory.Totals.Produced[MaterialKind.Yarn]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void BrokenRoadAndManualOnlyVacancySurviveSavingWithoutChangingContract()
    {
        var t = new TestTextile();
        t.Hire(t.City.Father, JobRole.Spinner);
        t.World.Roads.RemoveAll(r => r.Cell.X == 12);
        t.World.RebuildRoadNetwork();
        string path = TempPath();
        try
        {
            var saves = new WorldSaveService();
            saves.Save(t.World, path);
            var loaded = saves.Load(path);
            var worker = loaded.City.Residents.Single(r => r.Id == t.City.Father.Id);
            var seat = worker.Employment!.StaffPositionId;
            Assert.Equal(t.City.Father.Employment!.StaffPositionId, seat);
            Assert.False(loaded.City.Personnel.Vacancies.Single(v => v.StaffPositionId == seat).AutoFill);
            Assert.False(TextileFactoryService.Describe(loaded)[0].HasRoad);
            Assert.NotEmpty(loaded.City.Personnel.History);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void InconsistentReservationsAndCollidingContractsCannotReplaceGoodSave()
    {
        var t = new TestTextile();
        var world = t.World;
        t.Hire(t.City.Father, JobRole.Spinner);
        t.Supply(MaterialKind.Cotton, 8);
        var order = t.Queue("cotton-yarn", 2);
        t.Minute();
        Assert.NotEmpty(order.Batch.Allocation);
        string path = TempPath();
        try
        {
            var saves = new WorldSaveService();
            saves.Save(world, path);
            byte[] good = File.ReadAllBytes(path);
            var lot = Assert.Single(t.Factory.Warehouse.Lots);
            lot.Reserved++;
            Assert.Throws<InvalidDataException>(() => saves.Save(world, path));
            Assert.Equal(good, File.ReadAllBytes(path));
            lot.Reserved--;
            t.City.Mother.Employment = t.City.Father.Employment;
            Assert.Throws<InvalidDataException>(() => saves.Save(world, path));
            Assert.Equal(good, File.ReadAllBytes(path));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("{\"Personnel\":null}")]
    [InlineData("{\"Textile\":{\"LastProcessedMinute\":1000}}")]
    public void InvalidJsonModuleIsRejectedDuringLoad(string json)
    {
        string path = TempPath();
        try
        {
            WriteLegacy(path, 4, true, json);
            Assert.Throws<InvalidDataException>(() => new WorldSaveService().Load(path));
        }
        finally { File.Delete(path); }
    }

    private static string TempPath() => Path.Combine(Path.GetTempPath(), $"CityModules-{Guid.NewGuid():N}.sav");

    private static void WriteLegacy(string path, int version, bool waterSection, string city)
    {
        using var compressed = new GZipStream(File.Create(path), CompressionLevel.Fastest);
        using var writer = new BinaryWriter(compressed);
        writer.Write(0x43495459);
        writer.Write(version);
        writer.Write(42);
        writer.Write(1);
        writer.Write(1);
        writer.Write(0L);
        writer.Write(0L);
        writer.Write(4);
        writer.Write(true);
        writer.Write(2);
        writer.Write(Encoding.UTF8.GetBytes("[]"));
        writer.Write(0);
        if (version >= 2)
        {
            var json = Encoding.UTF8.GetBytes(city);
            writer.Write(json.Length);
            writer.Write(json);
        }
        if (waterSection) writer.Write(0);
        byte[] terrain = new byte[WorldChunk.Size * WorldChunk.Size * 7];
        for (int i = 0; i < WorldTile.ChunkCount * WorldTile.ChunkCount; i++) writer.Write(terrain);
    }
}
