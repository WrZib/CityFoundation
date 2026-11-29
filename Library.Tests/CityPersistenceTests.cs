using System.IO;
using System.IO.Compression;
using System.Text.Json;
using CityFoundation.ViewModels;
using Library.Models;
using Library.Persistence;
using Library.Population;
using Library.Simulation;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public class CityPersistenceTests
{
    [Fact]
    public void SaveDuringMovementPreservesPassengersProgressAndDeterministicContinuation()
    {
        var city = new TestCity();
        TransitSystem.CreateLine(city.World, [city.Home.Id, city.School.Id, city.Work.Id]);
        city.Car.MaximumSpeedKmH = 7;
        var engine = city.Engine(); engine.AdvanceGameTime(TimeSpan.FromSeconds(5));
        string path = Path.Combine(Path.GetTempPath(), "CityContinuation-" + Guid.NewGuid().ToString("N") + ".sav");
        try
        {
            var saves = new WorldSaveService(); saves.Save(city.World, path);
            var loaded = saves.Load(path);
            Assert.Equal(JsonSerializer.Serialize(city.World.City), JsonSerializer.Serialize(loaded.City));
            Assert.True(loaded.City.Vehicles.Single(v => v.Kind == VehicleKind.Car).Journey!.SegmentProgressMeters > 0);
            Assert.NotEmpty(loaded.City.Vehicles.Single(v => v.Kind == VehicleKind.Bus).PassengerIds);
            engine.AdvanceGameTime(TimeSpan.FromMinutes(10));
            CitySimulation.Create(loaded).AdvanceGameTime(TimeSpan.FromMinutes(10));
            Assert.Equal(city.World.Clock.Now, loaded.Clock.Now);
            Assert.Equal(JsonSerializer.Serialize(city.World.City), JsonSerializer.Serialize(loaded.City));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(1, 2)] [InlineData(1, 4)]
    [InlineData(2, 2)] [InlineData(2, 4)]
    [InlineData(3, 2)] [InlineData(3, 4)]
    public void LegacyTerrainSnapshotsRemainReadable(int version, int historicalSpeed)
    {
        string path = Path.Combine(Path.GetTempPath(), "CityLegacy-" + Guid.NewGuid().ToString("N") + ".sav");
        try
        {
            using (var zip = new GZipStream(File.Create(path), CompressionLevel.Fastest))
            using (var writer = new BinaryWriter(zip))
            {
                writer.Write(0x43495459); writer.Write(version); writer.Write(42); writer.Write(1); writer.Write(1);
                writer.Write(TimeSpan.FromDays(3).Ticks); writer.Write(0L); writer.Write(historicalSpeed); writer.Write(true);
                writer.Write(2); writer.Write(System.Text.Encoding.UTF8.GetBytes("[]")); writer.Write(0);
                if (version >= 2)
                {
                    var city = new CityState { LastDemographyDate = GameClock.Epoch.AddDays(3) };
                    byte[] data = JsonSerializer.SerializeToUtf8Bytes(city); writer.Write(data.Length); writer.Write(data);
                }
                var buffer = new byte[WorldChunk.Size * WorldChunk.Size * 7];
                for (int i = 0; i < WorldTile.ChunkCount * WorldTile.ChunkCount; i++) writer.Write(buffer);
            }
            var world = new WorldSaveService().Load(path);
            Assert.Empty(world.City.Residents); Assert.Empty(world.City.Buildings);
            Assert.Equal(world.Clock.Now.Date, world.City.LastDemographyDate);
            Assert.Equal(TerrainType.Water, world.GetCell(1023, 1023)!.Value.Terrain);
            Assert.True(world.Clock.IsPaused); Assert.Equal(1, world.Clock.Speed);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void InvalidPopulationCannotOverwriteExistingSave()
    {
        var city = new TestCity();
        string path = Path.Combine(Path.GetTempPath(), "CityInvalid-" + Guid.NewGuid().ToString("N") + ".sav");
        try
        {
            var saves = new WorldSaveService(); saves.Save(city.World, path);
            byte[] before = File.ReadAllBytes(path);
            city.Mother.HouseholdId = Guid.Empty;
            Assert.Throws<InvalidDataException>(() => saves.Save(city.World, path));
            Assert.Equal(before, File.ReadAllBytes(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ViewModelDemoProvidesPopulationStatisticsAndRouteTools()
    {
        var world = TestWorld.Create();
        for (int x = 10; x <= 90; x++) world.Roads.Add(new(new(x, 10), RoadType.Ordinary, RoadDirection.TwoWay));
        world.RebuildRoadNetwork(); var vm = new MainViewModel(); vm.Attach(world);
        vm.DemoCommand.Execute(null);
        Assert.Equal(12, vm.PopulationCount); Assert.Equal(12, vm.Residents.Count); Assert.Equal(5, vm.BuildingCount);
        Assert.Single(world.City.BusLines); Assert.True(vm.DemoCommand.CanExecute(null));
        vm.DemoCommand.Execute(null); Assert.Equal(12, vm.PopulationCount);
        Assert.Contains("уже содержит", vm.Notifications.History[0].Message);
        vm.SelectedResident = vm.Residents[0]; Assert.Contains(vm.SelectedResident.Name, vm.SelectedResidentInfo);
        vm.PreferenceCommand.Execute("Walk"); Assert.Equal(CommutePreference.Walk, vm.SelectedResident.Resident.Preference);
        vm.BeginRoute(TravelMode.Vehicle); vm.SelectRouteCell(new(10, 10)); vm.SelectRouteCell(new(30, 10));
        Assert.Equal(21, vm.PreviewRoute.Count); Assert.Contains("Маршрут:", vm.Status);
        world.Roads.RemoveAll(r => r.Cell == new RoadCell(20, 10)); world.RebuildRoadNetwork();
        vm.Advance(TimeSpan.FromSeconds(1)); Assert.Empty(vm.PreviewRoute);
    }

    [Fact]
    public void RoadConstructionCannotOverwriteOccupiedBuildingFootprint()
    {
        var city = new TestCity();
        var edit = new Library.Construction.RoadConstructionService(city.World).BeginEdit();
        edit.Preview(new(10, 11), new(20, 11), RoadType.Dirt, RoadDirection.TwoWay); edit.Commit();
        Assert.DoesNotContain(city.World.Roads, r => r.Cell == city.Home.Cell);
    }
}
