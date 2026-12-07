using System;
using System.IO;
using System.Linq;
using Library.Commerce;
using Library.Finance;
using Library.Integration;
using Library.Models;
using Library.Persistence;
using Library.Population;
using Library.Simulation;
using Xunit;

namespace Library.Tests;

public class CommerceTests
{
    //создаёт тестовый мир с небольшой дорогой
    private static World CreateWorld()
    {
        var world = TestWorld.Create();
        for (int x = 10; x <= 30; x++)
            world.Roads.Add(new Road(new RoadCell(x, 10), RoadType.Ordinary, RoadDirection.TwoWay));
        world.RebuildRoadNetwork();
        return world;
    }

    [Fact]
    public void PlaceShop_DeductsMoneyAndCreatesFacility()
    {
        var world = CreateWorld();
        var facility = new CommerceService().Place(world, new RoadCell(12, 11), CommerceType.Shop);

        var building = world.City.Buildings.Single(b => b.Id == facility.BuildingId);
        Assert.Equal(BuildingKind.Shop, building.Kind);
        Assert.Equal(4, building.Capacity);
        Assert.StartsWith("Магазин", building.Name);
        Assert.Equal(1_000_000m - 12_000m, world.City.Finance.Balance);
        Assert.Equal(100, facility.Stock);
        Assert.Equal(200, facility.StockCapacity);
        Assert.True(facility.Enabled);
        Assert.Single(world.City.Commerce.Facilities);
        Assert.Single(CommerceService.Describe(world));
    }

    [Fact]
    public void PlaceCafeAndGasStation_SetKindsAndWorkplaces()
    {
        var world = CreateWorld();
        var service = new CommerceService();
        var cafe = service.Place(world, new RoadCell(14, 11), CommerceType.Cafe);
        var gas = service.Place(world, new RoadCell(16, 11), CommerceType.GasStation);

        Assert.Equal(BuildingKind.Cafe, world.City.Buildings.Single(b => b.Id == cafe.BuildingId).Kind);
        Assert.Equal(BuildingKind.GasStation, world.City.Buildings.Single(b => b.Id == gas.BuildingId).Kind);
        Assert.Equal(5, world.City.Buildings.Single(b => b.Id == cafe.BuildingId).Capacity);
        Assert.Equal(3, world.City.Buildings.Single(b => b.Id == gas.BuildingId).Capacity);

        //коммерческие здания должны давать рабочие места жителям
        var sites = world.ActivitySites.GetSites(world).ToDictionary(s => s.Id);
        Assert.Equal(ActivitySiteKind.Work, sites[cafe.BuildingId].Kind);
        Assert.Equal(ActivitySiteKind.Work, sites[gas.BuildingId].Kind);
    }

    [Fact]
    public void HourlySales_IncreaseRevenueDecreaseStockAndCreditBudget()
    {
        var world = CreateWorld();
        var facility = new CommerceService().Place(world, new RoadCell(12, 11), CommerceType.Shop);
        decimal balanceAfterBuild = world.City.Finance.Balance;
        var engine = CitySimulation.Create(world);

        engine.AdvanceGameTime(TimeSpan.FromHours(1));

        var profile = CommerceCatalog.Shop;
        Assert.Equal(99, facility.Stock, 3);
        Assert.True(facility.Revenue > 0);
        Assert.Equal(facility.Revenue, world.City.Commerce.TotalRevenue, 3);
        Assert.Equal(1, facility.CustomersServed);
        Assert.Contains(world.City.Commerce.History, h => h.Kind == "Продажа" && h.FacilityId == facility.Id);
        Assert.Equal(balanceAfterBuild + (decimal)facility.Revenue - profile.HourlyExpense, world.City.Finance.Balance);
    }

    [Fact]
    public void DisabledFacility_DoesNotSell()
    {
        var world = CreateWorld();
        var facility = new CommerceService().Place(world, new RoadCell(12, 11), CommerceType.Cafe);
        new CommerceService().SetEnabled(world, facility.BuildingId, false);
        var engine = CitySimulation.Create(world);

        engine.AdvanceGameTime(TimeSpan.FromHours(1));

        Assert.Equal(40, facility.Stock, 3);
        Assert.Equal(0, facility.Revenue, 3);
        Assert.Equal(0, facility.CustomersServed);
        Assert.Empty(world.City.Commerce.History);
    }

    [Fact]
    public void LowStock_IsRestockedAutomatically()
    {
        var world = CreateWorld();
        var facility = new CommerceService().Place(world, new RoadCell(12, 11), CommerceType.Shop);
        facility.Stock = 5;
        var engine = CitySimulation.Create(world);

        engine.AdvanceGameTime(TimeSpan.FromHours(1));

        Assert.Equal(facility.StockCapacity, facility.Stock, 3);
        Assert.True(facility.Expenses > 0);
        Assert.Contains(world.City.Commerce.History, h => h.Kind == "Закупка");
    }

    [Fact]
    public void ManualRestock_RefillsStockAndChargesBudget()
    {
        var world = CreateWorld();
        var service = new CommerceService();
        var facility = service.Place(world, new RoadCell(12, 11), CommerceType.Shop);
        facility.Stock = 10;
        decimal before = world.City.Finance.Balance;

        service.Restock(world, facility.BuildingId);

        Assert.Equal(200, facility.Stock, 3);
        Assert.Equal(before - 190m * 55m, world.City.Finance.Balance);
    }

    [Fact]
    public void RemoveBuilding_CleansCommerceFacility()
    {
        var world = CreateWorld();
        var facility = new CommerceService().Place(world, new RoadCell(12, 11), CommerceType.Shop);

        new CityBuildingService().Remove(world, facility.BuildingId);

        Assert.Null(CommerceService.Find(world, facility.BuildingId));
        Assert.Empty(world.City.Commerce.Facilities);
        Assert.Empty(world.City.Buildings);
    }

    [Fact]
    public void SaveLoad_PreservesCommerceState()
    {
        string path = Path.Combine(Path.GetTempPath(), $"commerce-{Guid.NewGuid():N}.sav");
        try
        {
            var world = CreateWorld();
            var facility = new CommerceService().Place(world, new RoadCell(12, 11), CommerceType.Shop);
            new CommerceService().Place(world, new RoadCell(14, 11), CommerceType.GasStation);
            CitySimulation.Create(world).AdvanceGameTime(TimeSpan.FromHours(1));

            var saves = new WorldSaveService();
            saves.Save(world, path);
            var restored = saves.Load(path);

            Assert.Equal(2, restored.City.Commerce.Facilities.Count);
            var shop = restored.City.Commerce.Facilities.Single(f => f.Id == facility.Id);
            Assert.Equal(facility.Stock, shop.Stock, 3);
            Assert.Equal(facility.Revenue, shop.Revenue, 3);
            Assert.Equal(world.City.Commerce.TotalRevenue, restored.City.Commerce.TotalRevenue, 3);
            Assert.Equal(world.City.Commerce.History.Count, restored.City.Commerce.History.Count);
            Assert.Equal(world.City.Commerce.LastProcessedHour, restored.City.Commerce.LastProcessedHour);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Save_RejectsFacilityWithWrongBuildingKind()
    {
        string path = Path.Combine(Path.GetTempPath(), $"commerce-{Guid.NewGuid():N}.sav");
        try
        {
            var world = CreateWorld();
            var facility = new CommerceService().Place(world, new RoadCell(12, 11), CommerceType.Shop);
            facility.Type = CommerceType.Cafe;

            var saves = new WorldSaveService();
            Assert.Throws<InvalidDataException>(() => saves.Save(world, path));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
