using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Library.Models;
using Library.Persistence;
using Library.Simulation;
using Library.Generation;
using Library.Population;
using CityFoundation.ViewModels;
using Xunit;

namespace Library.Tests;

public class PersistenceTests
{
    [Fact]
    public void GeneratedDefaultWorldSurvivesSaveLoadAndHasConnectedHighways()
    {
        using var temporary = new TemporarySave();
        var original = new WorldGenerator().Generate(12345);
        new DemoDistrictService().Create(original);
        CitySimulation.Create(original).AdvanceGameTime(TimeSpan.FromHours(1));
        Assert.Equal(12, original.City.Residents.Count(r => r.IsAlive));
        Assert.Single(original.City.BusLines);
        Assert.All(original.City.Residents.Where(r => r.Employment != null), r => Assert.Equal(r.Employment!.WorkplaceId, r.CurrentBuildingId));
        Assert.All(original.City.Residents.Where(r => r.Education.SchoolId != null), r => Assert.Equal(r.Education.SchoolId, r.CurrentBuildingId));
        Assert.Equal(5, original.Width); Assert.Equal(5, original.Height);
        Assert.NotEmpty(original.Roads);
        var queue = new Queue<RoadCell>(); var visited = new HashSet<RoadCell>();
        queue.Enqueue(original.Roads[0].Cell);
        while (queue.TryDequeue(out var cell))
            if (visited.Add(cell)) foreach (var next in original.RoadNetwork.GetNeighbours(cell)) queue.Enqueue(next);
        Assert.Equal(original.Roads.Count, visited.Count);
        var saves = new WorldSaveService(); saves.Save(original, temporary.Path);
        var restored = saves.Load(temporary.Path);
        Assert.Equal(original.Roads.Count, restored.RoadNetwork.Roads.Count);
        Assert.Equal(JsonSerializer.Serialize(original.City), JsonSerializer.Serialize(restored.City));
        Assert.Equal(JsonSerializer.Serialize(original.ResourceDeposits), JsonSerializer.Serialize(restored.ResourceDeposits));
        Assert.NotEmpty(original.WaterBodies); Assert.Equal(original.WaterBodies, restored.WaterBodies);
        foreach (int x in new[] { 0, 63, 64, 1023, 1024, 2048, 4096, 5119 })
            foreach (int y in new[] { 0, 63, 64, 1023, 1024, 2048, 4096, 5119 })
                Assert.Equal(original.GetCell(x, y), restored.GetCell(x, y));
    }

    [Fact]
    public void RoundTripPreservesEveryCellResourcesRoadsAndClock()
    {
        using var temporary = new TemporarySave();
        var world = TestWorld.Create();
        foreach (var (x, y) in new[] { (0, 0), (63, 64), (64, 63), (1023, 1023), (500, 700) })
            TestWorld.SetCell(world, x, y, new(x - y, TerrainType.Hills, 13, false) { ResourceDepositId = 7 });
        world.ResourceDeposits.Add(new()
        {
            Id = 7,
            Type = ResourceType.Iron,
            CenterX = 63,
            CenterY = 64,
            RadiusCells = 10,
            AreaCells = 5,
            TotalAmount = 100,
            RemainingAmount = 37.5,
            Richness = .6,
            DepthMeters = 12,
            ShapeSeed = 42,
            SizeMeters = 50
        });
        world.Roads.Add(new(new(10, 10), RoadType.Dirt, RoadDirection.OneWay) { OneWayFrom = new(9, 10) });
        world.Roads.Add(new(new(11, 10), RoadType.Ordinary, RoadDirection.TwoWay));
        world.Clock.SetSpeed(100); new SimulationEngine(world).Advance(TimeSpan.FromTicks(123_456)); world.Clock.SetPaused(true);
        var saves = new WorldSaveService(); saves.Save(world, temporary.Path);
        var loaded = saves.Load(temporary.Path);
        Assert.Equal(world.Seed, loaded.Seed); Assert.Equal(world.Width, loaded.Width); Assert.Equal(world.Height, loaded.Height);
        Assert.Equal(world.Clock.Now, loaded.Clock.Now); Assert.Equal(world.Clock.PendingTicks, loaded.Clock.PendingTicks);
        Assert.Equal(100, loaded.Clock.Speed); Assert.True(loaded.Clock.IsPaused);
        Assert.Equal(JsonSerializer.Serialize(world.ResourceDeposits), JsonSerializer.Serialize(loaded.ResourceDeposits));
        Assert.Equal(JsonSerializer.Serialize(world.Roads), JsonSerializer.Serialize(loaded.Roads));
        Assert.Equal(2, loaded.RoadNetwork.FindShortestRoute(new(10, 10), new(11, 10)).Count);
        for (int x = 0; x < world.TotalCellWidth; x++)
            for (int y = 0; y < world.TotalCellHeight; y++)
                if (!world.GetCell(x, y)!.Value.Equals(loaded.GetCell(x, y)!.Value)) Assert.Fail($"Cell differs at {x},{y}");
    }

    [Fact]
    public void FailedSavePreservesPreviousFileAndRemovesTemporaryFile()
    {
        using var temporary = new TemporarySave(); var saves = new WorldSaveService();
        var world = TestWorld.Create(); saves.Save(world, temporary.Path);
        byte[] original = File.ReadAllBytes(temporary.Path);
        world.Tiles[0, 0].Chunks[1, 0] = null!;
        Assert.Throws<InvalidDataException>(() => saves.Save(world, temporary.Path));
        Assert.Equal(original, File.ReadAllBytes(temporary.Path));
        Assert.Single(Directory.GetFiles(temporary.DirectoryPath));
    }

    [Fact]
    public void AbsoluteLakeBedAndSurfaceSurviveSaveAndInvalidWaterCannotOverwriteIt()
    {
        using var temporary = new TemporarySave(); var world = TestWorld.Create();
        for (int x = 100; x <= 180; x++) for (int y = 100; y <= 180; y++) TestWorld.SetCell(world, x, y, new(47, TerrainType.Water));
        world.WaterBodies.Add(new(140, 140, 50));
        var saves = new WorldSaveService();
        saves.Save(world, temporary.Path);
        string legacyPath = Path.Combine(temporary.DirectoryPath, "lake-v3.sav");
        WriteVersion3LakeSave(legacyPath, world);

        var paths = new[] { temporary.Path, legacyPath };
        foreach (string path in paths)
        {
            var loaded = saves.Load(path);
            Assert.Equal(world.WaterBodies, loaded.WaterBodies);
            var field = new Library.Terrain.TerrainHeightField(loaded);
            Assert.Equal(50, field.WaterLevel(140, 140));
            Assert.Equal(47, field.SourceHeight(140, 140));
        }

        world.WaterBodies[0] = new(140, 140, float.NaN);
        foreach (string path in paths)
        {
            byte[] before = File.ReadAllBytes(path);
            Assert.Throws<InvalidDataException>(() => saves.Save(world, path));
            Assert.Equal(before, File.ReadAllBytes(path));
        }
    }

    private static void WriteVersion3LakeSave(string path, World world)
    {
        // The terrain variant of v3 stores a water section followed by terrain up to EOF.
        using var zip = new GZipStream(File.Create(path), CompressionLevel.Fastest);
        using var writer = new BinaryWriter(new BufferedStream(zip, 64 * 1024));
        writer.Write(0x43495459);
        writer.Write(3);
        writer.Write(world.Seed);
        writer.Write(world.Width);
        writer.Write(world.Height);
        writer.Write(world.Clock.ElapsedTicks);
        writer.Write(world.Clock.PendingTicks);
        writer.Write(world.Clock.Speed);
        writer.Write(world.Clock.IsPaused);
        writer.Write(2);
        writer.Write("[]"u8); // Resource deposits.
        writer.Write(0); // Roads.
        writer.Write(2);
        writer.Write("{}"u8); // City state.
        writer.Write(world.WaterBodies.Count);
        foreach (var water in world.WaterBodies)
        {
            writer.Write(water.SeedX);
            writer.Write(water.SeedY);
            writer.Write(water.SurfaceHeight);
        }

        foreach (var tile in world.Tiles)
        foreach (var chunk in tile.Chunks)
        foreach (var cell in chunk.Cells)
        {
            writer.Write((short)cell.Height);
            writer.Write((byte)cell.Terrain);
            writer.Write((byte)cell.Slope);
            writer.Write(cell.IsBuildable);
            writer.Write(cell.ResourceDepositId);
        }
    }

    [Fact]
    public void TruncatedValidSnapshotIsRejected()
    {
        using var temporary = new TemporarySave(); var saves = new WorldSaveService();
        saves.Save(TestWorld.Create(), temporary.Path);
        byte[] bytes = File.ReadAllBytes(temporary.Path);
        File.WriteAllBytes(temporary.Path, bytes[..(bytes.Length / 2)]);
        Assert.Throws<InvalidDataException>(() => saves.Load(temporary.Path));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(100)]
    public void TruncatedOrOldSavesGiveControlledError(int length)
    {
        using var temporary = new TemporarySave(); File.WriteAllBytes(temporary.Path, new byte[length]);
        Assert.Throws<InvalidDataException>(() => new WorldSaveService().Load(temporary.Path));
    }

    [Theory]
    [InlineData(99, 1, 1)]
    [InlineData(1, 1000000, 1)]
    [InlineData(1, -1, 1)]
    public void UnsupportedVersionOrDimensionsAreRejectedBeforeWorldAllocation(int version, int width, int height)
    {
        using var temporary = new TemporarySave();
        using (var zip = new GZipStream(File.Create(temporary.Path), CompressionLevel.Fastest))
        using (var writer = new BinaryWriter(zip))
        { writer.Write(0x43495459); writer.Write(version); writer.Write(42); writer.Write(width); writer.Write(height); }
        Assert.Throws<InvalidDataException>(() => new WorldSaveService().Load(temporary.Path));
    }

    [Fact]
    public async Task FailedLoadLeavesViewModelWorldIntact()
    {
        using var temporary = new TemporarySave(); File.WriteAllText(temporary.Path, "old placeholder");
        var vm = new MainViewModel(); var world = new World(); vm.Attach(world);
        await Assert.ThrowsAsync<InvalidDataException>(() => vm.LoadAsync(temporary.Path));
        Assert.Same(world, vm.World);
    }

    [Fact]
    public void InvalidRoadDirectionCannotBeSaved()
    {
        using var temporary = new TemporarySave(); var world = new World();
        world.Roads.Add(new(new(0, 0), RoadType.Dirt, RoadDirection.OneWay));
        Assert.Throws<InvalidDataException>(() => new WorldSaveService().Save(world, temporary.Path));
        Assert.False(File.Exists(temporary.Path));
    }

    private sealed class TemporarySave : IDisposable
    {
        public string DirectoryPath { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CityFoundationTests-" + Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(DirectoryPath, "world.sav");
        public TemporarySave() => Directory.CreateDirectory(DirectoryPath);
        public void Dispose()
        {
            foreach (var file in Directory.GetFiles(DirectoryPath)) File.Delete(file);
            Directory.Delete(DirectoryPath);
        }
    }
}
