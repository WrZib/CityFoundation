using System.Diagnostics;
using System.Text.Json;
using Library.Construction;
using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Simulation;
using Library.Textile;
using Xunit;
using Xunit.Abstractions;

namespace Library.Tests;

public class TextileProductionTests(ITestOutputHelper output)
{
    [Fact]
    public void FactoryUsesTheCityFootprintAndCreatesThreeStaffedWorkshops()
    {
        var test = new TestTextile();
        var world = test.World;
        var factory = test.Factory;
        var site = Assert.Single(world.City.Personnel.Sites);
        Assert.Equal(factory.BuildingId, site.BuildingId);
        Assert.Equal(BuildingKind.Workplace, world.City.Buildings.Single(b => b.Id == site.BuildingId).Kind);
        Assert.Equal(12, world.City.Personnel.Positions.Count);
        Assert.Equal(7, world.City.Personnel.Jobs.Count);
        Assert.Equal(3, factory.Workshops.Count);
        Assert.All(factory.Workshops, w => Assert.Equal(TextileCatalog.Machine(w.Stage), Assert.Single(Assert.Single(w.Lines).Machines).Kind));
        Assert.DoesNotContain(world.City.Residents, r => r.Employment != null);

        var cell = world.City.Buildings.Single(b => b.Id == site.BuildingId).Cell;
        var edit = new RoadConstructionService(world).BeginEdit();
        var road = edit.Preview(cell, cell, RoadType.Ordinary, RoadDirection.TwoWay);
        Assert.Equal(RoadFailure.Building, road.Failure!.Code);
        edit.Cancel();
        Assert.DoesNotContain(world.Roads, r => r.Cell == cell);
    }

    [Theory]
    [InlineData("water")]
    [InlineData("mountain")]
    [InlineData("building")]
    [InlineData("road")]
    [InlineData("access")]
    [InlineData("outside")]
    public void InvalidPlacementDoesNotChangeCityOrRandomState(string obstacle)
    {
        var city = new TestCity();
        var world = city.World;
        var cell = obstacle switch
        {
            "building" => city.Work.Cell,
            "road" => city.Work.Entrance,
            "access" => new RoadCell(15, 20),
            "outside" => new RoadCell(-1, 0),
            _ => new RoadCell(14, 9)
        };
        if (obstacle == "water") TestWorld.SetConstructionCell(world, cell.X, cell.Y, false);
        if (obstacle == "mountain")
            TestWorld.SetCell(world, cell.X * ConstructionGrid.CellSize, cell.Y * ConstructionGrid.CellSize,
                new(3000, TerrainType.Mountains, 0, false));
        string before = JsonSerializer.Serialize(world.City);
        Assert.Throws<InvalidOperationException>(() => new TextileFactoryService().Place(world, cell));
        Assert.Equal(before, JsonSerializer.Serialize(world.City));
    }

    [Fact]
    public void WarehouseRejectsInvalidInputsAndCountsOnlyCompatibleUnits()
    {
        var test = new TestTextile();
        var warehouse = test.Factory.Warehouse;
        warehouse.RawCapacity = 9;
        test.Supply(MaterialKind.Cotton, 5);
        test.Supply(MaterialKind.Wool, 4);
        Assert.Throws<InvalidOperationException>(() => test.Supply(MaterialKind.SyntheticFiber, 1));
        Assert.Throws<ArgumentException>(() => test.Supply(MaterialKind.Cotton, -1));
        Assert.Throws<ArgumentException>(() => test.Supply(MaterialKind.Fabric, 1));
        Assert.Equal(2, warehouse.Lots.Count);
        Assert.Equal(9, WarehouseService.Used(warehouse, StorageKind.Raw));
        Assert.Equal(0, WarehouseService.Used(warehouse, StorageKind.Fabric));
        Assert.Throws<InvalidOperationException>(() => WarehouseService.Withdraw(test.World, test.Id, MaterialKind.Cotton, 6));
        Assert.Throws<ArgumentException>(() => ProductionOrderService.Create(test.World, test.Id, "unknown", 1));
        Assert.Throws<ArgumentException>(() => ProductionOrderService.Create(test.World, test.Id, "cotton-yarn", int.MaxValue));
    }

    [Fact]
    public void CitySimulationProducesYarnFabricAndFinishedProductsUsingRealCommutes()
    {
        var test = new TestTextile(7.5);
        var world = test.World;
        var spinner = test.City.Mother;
        var weaver = test.City.Father;
        var thirdResident = test.AddWorkers(11)[0];
        test.Hire(spinner, JobRole.Spinner);
        test.Hire(weaver, JobRole.Weaver);
        test.Hire(thirdResident, JobRole.Seamster);
        test.Supply(MaterialKind.Cotton, 4);
        var yarn = test.Queue("cotton-yarn", 2);
        var fabric = test.Queue("fabric", 1);
        var shirt = test.Queue("t-shirt", 1);
        var engine = test.City.Engine();
        engine.AdvanceGameTime(TimeSpan.FromMinutes(2));
        Assert.Equal(OrderStatus.WaitingWorkers, yarn.Status);
        Assert.Equal(OrderStatus.WaitingMaterials, fabric.Status);
        Assert.Equal(0, yarn.Batch.WorkDone);

        engine.AdvanceGameTime(TimeSpan.FromHours(1.5));
        Assert.All(new[] { spinner, weaver, thirdResident }, r =>
        {
            Assert.Equal(test.Id, r.CurrentBuildingId);
            Assert.Equal(ResidentActivity.Working, r.Activity);
        });
        Assert.All(new[] { yarn, fabric, shirt }, order => Assert.Equal(OrderStatus.Completed, order.Status));
        Assert.Equal(0, test.Available(MaterialKind.Cotton));
        Assert.Equal(0, test.Available(MaterialKind.Yarn));
        Assert.Equal(0, test.Available(MaterialKind.Fabric));
        Assert.Equal(2, test.Available(MaterialKind.TShirt));
        Assert.Equal(3, test.Factory.Totals.CompletedOrders);
        Assert.Equal(2, test.Factory.Totals.Produced[MaterialKind.Yarn]);
        Assert.Equal(3, test.Factory.Totals.Produced[MaterialKind.Fabric]);
        Assert.Equal(4, test.Factory.Totals.Consumed[MaterialKind.Cotton]);
        Assert.Contains(test.Factory.History, e => e.Message.Contains("Заказ завершён"));
    }

    [Fact]
    public void OnlyRoleMatchedPresentWorkersAreAssignedOncePerMinuteByPriority()
    {
        var test = new TestTextile();
        test.Hire(test.City.Father, JobRole.Spinner);
        test.Hire(test.City.Mother, JobRole.Storekeeper);
        test.SetAtWork(test.City.Mother);
        var workshop = test.Factory.Workshops.Single(w => w.Stage == TextileStage.Spinning);
        var factoryService = new TextileFactoryService();
        factoryService.AddLine(test.World, test.Id, workshop.Id, "Резервная линия");
        test.Supply(MaterialKind.Cotton, 12);
        var low = test.Queue("cotton-yarn", 2, 1);
        var high = test.Queue("cotton-yarn", 2, 2);
        test.Minute();
        Assert.Equal(OrderStatus.WaitingWorkers, high.Status);
        Assert.Equal(0, high.Batch.WorkDone);

        test.SetAtWork(test.City.Father);
        test.Minute();
        Assert.Equal(2, high.Batch.WorkDone);
        Assert.Equal(0, low.Batch.WorkDone);
        Assert.Equal(OrderStatus.WaitingWorkers, low.Status);
        Assert.Equal(2, workshop.LastMinuteWork);

        new TextileProductionSystem().Update(test.World, TimeSpan.FromSeconds(1));
        Assert.Equal(2, high.Batch.WorkDone);
        Assert.Equal(8, test.Available(MaterialKind.Cotton) + WarehouseService.Reserved(test.Factory.Warehouse, MaterialKind.Cotton));
    }

    [Fact]
    public void DisabledEquipmentAndPauseStopWorkAndReleaseDoesNotSupplyLabour()
    {
        var test = new TestTextile();
        test.Hire(test.City.Father, JobRole.Spinner);
        test.SetAtWork(test.City.Father);
        var service = new TextileFactoryService();
        var workshop = test.Factory.Workshops.Single(w => w.Stage == TextileStage.Spinning);
        var line = Assert.Single(workshop.Lines);
        var machine = Assert.Single(line.Machines);
        service.SetMachineEnabled(test.World, test.Id, line.Id, machine.Id, false);
        test.Supply(MaterialKind.Wool, 6);
        var order = test.Queue("wool-yarn", 3);
        test.Minute();
        Assert.Equal(OrderStatus.WaitingEquipment, order.Status);
        Assert.Equal(0, order.Batch.WorkDone);
        service.SetMachineEnabled(test.World, test.Id, line.Id, machine.Id, true);
        test.Minute();
        Assert.Equal(OrderStatus.Running, order.Status);
        Assert.Equal(2, order.Batch.WorkDone);

        ProductionOrderService.Pause(test.World, test.Id, order.Id);
        test.Minute();
        Assert.Equal(2, order.Batch.WorkDone);
        Assert.Equal(0, workshop.LastMinuteWork);
        ProductionOrderService.Resume(test.World, test.Id, order.Id);
        test.Minute();
        Assert.Equal(4, order.Batch.WorkDone);
        new PersonnelService().Dismiss(test.World, test.City.Father.Id);
        test.Minute();
        Assert.Equal(OrderStatus.WaitingWorkers, order.Status);
        Assert.Equal(4, order.Batch.WorkDone);
    }

    [Fact]
    public void CancelReleasesReservedLotsBeforeWorkAndCountsLossesAfterWork()
    {
        var test = new TestTextile();
        test.Supply(MaterialKind.SyntheticFiber, 1);
        test.Supply(MaterialKind.SyntheticFiber, 5);
        var early = test.Queue("synthetic-yarn", 2);
        test.Minute();
        Assert.Equal(OrderStatus.WaitingWorkers, early.Status);
        Assert.Equal(2, early.Batch.Allocation.Count);
        Assert.Equal(4, WarehouseService.Reserved(test.Factory.Warehouse, MaterialKind.SyntheticFiber));
        Assert.Throws<InvalidOperationException>(() => WarehouseService.Withdraw(test.World, test.Id, MaterialKind.SyntheticFiber, 3));
        ProductionOrderService.Cancel(test.World, test.Id, early.Id);
        ProductionOrderService.Cancel(test.World, test.Id, early.Id);
        Assert.Equal(6, test.Available(MaterialKind.SyntheticFiber));
        Assert.Empty(test.Factory.Totals.Lost);

        test.Hire(test.City.Father, JobRole.Spinner);
        test.SetAtWork(test.City.Father);
        var late = test.Queue("synthetic-yarn", 2);
        test.Minute();
        Assert.Equal(2, late.Batch.WorkDone);
        ProductionOrderService.Cancel(test.World, test.Id, late.Id);
        ProductionOrderService.Cancel(test.World, test.Id, late.Id);
        Assert.Equal(2, test.Available(MaterialKind.SyntheticFiber));
        Assert.Equal(4, test.Factory.Totals.Lost[MaterialKind.SyntheticFiber]);
        Assert.Equal(0, test.Available(MaterialKind.Yarn));
        Assert.Empty(late.Batch.Allocation);
    }

    [Fact]
    public void FinishedBatchWaitsForSpaceAndPostsExactlyOnce()
    {
        var test = new TestTextile();
        test.Factory.Warehouse.YarnCapacity = 2;
        test.Hire(test.City.Father, JobRole.Spinner);
        test.SetAtWork(test.City.Father);
        test.Supply(MaterialKind.Cotton, 6);
        var first = test.Queue("cotton-yarn", 1);
        test.Minute(3);
        Assert.Equal(OrderStatus.Completed, first.Status);
        var pending = test.Queue("cotton-yarn", 2);
        test.Minute(6);
        Assert.Equal(OrderStatus.WaitingStorage, pending.Status);
        Assert.Equal(pending.RequiredWork, pending.Batch.WorkDone);
        Assert.Equal(0, pending.Batch.PostedOutput);
        test.Minute(2);
        Assert.Equal(1, test.Available(MaterialKind.Yarn));
        Assert.Equal(6, test.Factory.Totals.Consumed[MaterialKind.Cotton]);
        WarehouseService.Withdraw(test.World, test.Id, MaterialKind.Yarn, 1);
        test.Minute(2);
        Assert.Equal(OrderStatus.Completed, pending.Status);
        Assert.Equal(2, pending.Batch.PostedOutput);
        Assert.Equal(2, test.Available(MaterialKind.Yarn));
        Assert.Equal(3, test.Factory.Totals.Produced[MaterialKind.Yarn]);
    }

    [Fact]
    public void RoadRepairsRestoreCommuteAndProductionWithoutReplacingManualContract()
    {
        var test = new TestTextile(7.5);
        var world = test.World;
        test.Hire(test.City.Mother, JobRole.Spinner);
        var contract = test.City.Mother.Employment;
        var gap = new RoadCell(11, 10);
        var road = world.Roads.Single(r => r.Cell == gap);
        world.Roads.Remove(road);
        world.RebuildRoadNetwork();
        test.Supply(MaterialKind.Cotton, 2);
        var order = test.Queue("cotton-yarn", 1);
        var engine = test.City.Engine();
        engine.AdvanceGameTime(TimeSpan.FromHours(1));
        Assert.Same(contract, test.City.Mother.Employment);
        Assert.Equal(OrderStatus.WaitingWorkers, order.Status);
        Assert.Equal(0, order.Batch.WorkDone);

        world.Roads.Add(road);
        world.RebuildRoadNetwork();
        engine.AdvanceGameTime(TimeSpan.FromMinutes(20));
        Assert.Same(contract, test.City.Mother.Employment);
        Assert.Equal(test.Id, test.City.Mother.CurrentBuildingId);
        Assert.Equal(OrderStatus.Completed, order.Status);
    }

    [Fact]
    public void FactoryDemolitionUsesSharedServiceAndLeavesNoOrphanedOrdersOrSeats()
    {
        var test = new TestTextile();
        test.Hire(test.City.Mother, JobRole.Spinner);
        test.Supply(MaterialKind.Cotton, 10);
        test.Queue("cotton-yarn", 1);
        test.Minute();
        Assert.Contains("10 кг", TextileFactoryService.DemolitionImpact(test.World, test.Id));
        var site = Assert.Single(test.World.City.Personnel.Sites);
        Assert.Throws<InvalidOperationException>(() => new PersonnelService().DeleteStructure(test.World, StructureKind.Site, site.Id));
        new CityBuildingService().Remove(test.World, test.Id);
        Assert.Empty(test.World.City.Textile.Factories);
        Assert.Empty(test.World.City.Personnel.Positions);
        Assert.Empty(test.World.City.Personnel.Vacancies);
        Assert.Null(test.City.Mother.Employment);
        Assert.Equal("Снос предприятия", test.World.City.Personnel.History.Last().Reason);
        Assert.Contains(test.City.Work, test.World.City.Buildings);
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(10, 10)]
    [InlineData(100, 1)]
    public void ClockCadenceAndPausePreserveMinuteProcessing(int speed, int realSeconds)
    {
        var test = new TestTextile();
        var world = test.World;
        test.Supply(MaterialKind.Cotton, 20);
        var order = test.Queue("cotton-yarn", 1);
        test.Hire(test.City.Father, JobRole.Spinner);
        var engine = test.City.Engine();
        world.Clock.SetSpeed(speed);
        world.Clock.SetPaused(true);
        long start = world.Clock.ElapsedTicks;
        engine.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(start, world.Clock.ElapsedTicks);
        Assert.Equal(OrderStatus.Queued, order.Status);
        engine.AdvanceGameTime(TimeSpan.FromMinutes(1));
        Assert.Equal((start + TimeSpan.TicksPerMinute) / TimeSpan.TicksPerMinute, world.City.Textile.LastProcessedMinute);
        world.Clock.SetPaused(false);
        engine.Advance(TimeSpan.FromSeconds(realSeconds));
        Assert.Equal((start + 101 * TimeSpan.TicksPerMinute) / TimeSpan.TicksPerMinute, world.City.Textile.LastProcessedMinute);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Equal(1, test.Available(MaterialKind.Yarn));
    }

    [Fact]
    public void ThreeActiveFactoriesAt100xProcessOnlyMinuteBoundariesWithoutMapRevision()
    {
        var test = new TestTextile();
        var service = new TextileFactoryService();
        var world = test.World;
        var workers = new[] { test.City.Father, test.City.Mother, test.AddWorkers(11)[0] };
        var factories = new[] { test.Factory, service.Place(world, new(13, 9)), service.Place(world, new(14, 9)) };
        var orders = new List<ProductionOrder>();
        for (int i = 0; i < factories.Length; i++)
        {
            var id = factories[i].BuildingId;
            test.Hire(workers[i], JobRole.Spinner, id);
            WarehouseService.SupplyRaw(world, id, MaterialKind.Cotton, 400);
            var order = ProductionOrderService.Create(world, id, "cotton-yarn", 200);
            ProductionOrderService.Start(world, id, order.Id);
            orders.Add(order);
        }
        var engine = test.City.Engine();
        engine.AdvanceGameTime(TimeSpan.FromMinutes(1));
        long start = world.City.Textile.LastProcessedMinute;
        long revision = world.City.Revision;
        world.Clock.SetSpeed(100);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        engine.Advance(TimeSpan.FromSeconds(1));
        watch.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.Equal(start + 100, world.City.Textile.LastProcessedMinute);
        Assert.Equal(revision, world.City.Revision);
        Assert.All(orders, o => Assert.InRange(o.Batch.WorkDone, 190, 202));
        output.WriteLine($"3 фабрики ×100, 6000 игровых секунд, 100 минутных интервалов: {watch.Elapsed.TotalMilliseconds:F2} мс, {allocated} байт.");
    }
}

internal sealed class TestTextile(double hour = 8)
{
    private TestCity? city;
    private TextileFactory? factory;
    public TestCity City => city ??= new TestCity(hour);
    public World World => City.World;
    public TextileFactory Factory => factory ??= new TextileFactoryService().Place(World, new(12, 9));
    public Guid Id => Factory.BuildingId;

    public void Hire(Resident resident, JobRole role, Guid? buildingId = null)
    {
        var id = buildingId ?? Id;
        var state = World.City.Personnel;
        var site = state.Sites.Single(s => s.BuildingId == id);
        var job = state.Jobs.Single(j => j.OrganizationId == site.OrganizationId && j.Role == role);
        var seat = state.Positions.First(p => p.SiteId == site.Id && p.JobId == job.Id &&
            !World.City.Residents.Any(r => r.Employment?.StaffPositionId == p.Id));
        new PersonnelService().Hire(World, resident.Id, seat.Id);
    }

    public Resident[] AddWorkers(int x)
    {
        var home = new CityBuildingService().Place(World, new(x, 11), BuildingKind.Home);
        var family = new PopulationService().SettleFamily(World, home.Id, false);
        return World.City.Residents.Where(r => r.Id == family.FatherId || r.Id == family.MotherId).ToArray();
    }

    public void SetAtWork(Resident resident)
    {
        resident.CurrentBuildingId = resident.Employment!.WorkplaceId;
        resident.Activity = ResidentActivity.Working;
    }

    public ProductionOrder Queue(string recipe, int units, int priority = 0)
    {
        var order = ProductionOrderService.Create(World, Id, recipe, units, priority);
        ProductionOrderService.Start(World, Id, order.Id);
        return order;
    }

    public void Supply(MaterialKind material, int quantity) => WarehouseService.SupplyRaw(World, Id, material, quantity);
    public int Available(MaterialKind material) => WarehouseService.Available(Factory.Warehouse, material);

    public void Minute(int number = 1)
    {
        var engine = new SimulationEngine(World);
        engine.AddSystem(new TextileProductionSystem());
        engine.AdvanceGameTime(TimeSpan.FromMinutes(number));
    }
}
