using CityFoundation.ViewModels;
using Library.Construction;
using Library.Models;
using Library.Population;
using Xunit;

namespace Library.Tests;

public class NotificationTests
{
    [Fact]
    public void RepeatedFailuresCoalesceAndExpiryKeepsCopyableHistory()
    {
        var now = DateTimeOffset.Now;
        var center = new NotificationCenter(() => now);
        var first = center.Error("Строительство", "Здесь вода.");
        now = now.AddSeconds(1);
        Assert.Same(first, center.Error("Строительство", "Здесь вода."));
        Assert.Single(center.Visible); Assert.Single(center.History); Assert.Equal(2, first.RepeatCount);
        Assert.Contains("Здесь вода.", first.CopyText);
        now = now.AddSeconds(12); center.Expire();
        Assert.Empty(center.Visible); Assert.Single(center.History);
        Assert.False(first.IsVisible);
        center.ToggleHistoryCommand.Execute(null); Assert.True(center.IsHistoryOpen);
    }

    [Fact]
    public void NotificationQueuesAreBoundedAndDismissDoesNotDeleteHistory()
    {
        var center = new NotificationCenter();
        for (int i = 0; i < 105; i++) center.Error("Ошибка", i.ToString());
        Assert.Equal(3, center.Visible.Count); Assert.Equal(100, center.History.Count);
        var last = center.Visible[0]; center.Dismiss(last.Id);
        Assert.Equal(2, center.Visible.Count); Assert.Contains(last, center.History);
    }

    [Fact]
    public void PartialRoadExplainsExactObstacleAndCanBeCancelled()
    {
        var world = TestWorld.Create(); TestWorld.SetConstructionCell(world, 13, 10, false);
        var edit = new RoadConstructionService(world).BeginEdit();
        var result = edit.Preview(new(10, 10), new(16, 10), RoadType.Dirt, RoadDirection.TwoWay);
        Assert.True(result.IsPartial); Assert.Equal(3, result.ChangedCells); Assert.Equal(7, result.RequestedCells);
        Assert.Equal(RoadFailure.Water, result.Failure!.Code); Assert.Equal(new RoadCell(13, 10), result.Failure.Cell);
        Assert.Contains("13, 10", result.Message); Assert.Contains("воде", result.Message);
        edit.Cancel(); Assert.Empty(world.Roads);
    }

    [Fact]
    public void RoadRejectionsDistinguishSpacingUnchangedEmptyEraseAndBounds()
    {
        var world = TestWorld.Create(); var service = new RoadConstructionService(world);
        RoadEditResult Apply(RoadCell a, RoadCell b, bool erase = false)
        { var edit = service.BeginEdit(); edit.Preview(a, b, RoadType.Dirt, RoadDirection.TwoWay, erase); return edit.Commit(); }
        Assert.True(Apply(new(10, 10), new(16, 10)).HasChanges);
        Assert.Equal(RoadFailure.NoChange, Apply(new(10, 10), new(16, 10)).Failure!.Code);
        var spacing = Apply(new(10, 11), new(16, 11));
        Assert.False(spacing.HasChanges); Assert.Equal(RoadFailure.Spacing, spacing.Failure!.Code);
        Assert.Contains("Жёлтый", spacing.Message);
        Assert.Equal(RoadFailure.NoRoad, Apply(new(30, 30), new(31, 30), true).Failure!.Code);
        Assert.Equal(RoadFailure.OutsideWorld, Apply(new(-1, 0), new(1, 0)).Failure!.Code);
    }

    [Fact]
    public void RoadRejectionsDistinguishBuildingMountainAndSlope()
    {
        var city = new TestCity(); var service = new RoadConstructionService(city.World);
        var edit = service.BeginEdit();
        Assert.Equal(RoadFailure.Building, edit.Preview(city.Home.Cell, city.Home.Cell, RoadType.Dirt, RoadDirection.TwoWay).Failure!.Code);
        edit.Cancel();
        TestWorld.SetCell(city.World, 150, 150, new(40, TerrainType.Mountains, 0, false));
        Assert.Equal(RoadFailure.Mountains, service.CheckTerrain(new(30, 30))!.Code);
        TestWorld.SetCell(city.World, 150, 150, new(10, TerrainType.Plains, 9, false));
        Assert.Equal(RoadFailure.Slope, service.CheckTerrain(new(30, 30))!.Code);
    }

    [Fact]
    public void BuildingsSettlementSelectionTransportAndRoutesPublishReasonsWithoutMutatingOnFailure()
    {
        var city = new TestCity(); var vm = new MainViewModel(); vm.Attach(city.World);
        string Last() => vm.Notifications.History[0].Message;
        vm.PlaceBuilding(new(20, 10), BuildingKind.Home); Assert.Contains("занята дорогой", Last());
        Assert.Equal(3, vm.BuildingCount);
        vm.RemoveBuilding(new(30, 30)); Assert.Contains("клетку здания", Last());
        vm.SettleFamily(city.Work.Cell); Assert.Contains("жилой дом", Last());
        vm.SettleFamily(city.Home.Cell); Assert.Equal(8, vm.PopulationCount);
        vm.SettleFamily(city.Home.Cell); Assert.Equal(8, vm.PopulationCount); Assert.Contains("свободно 0 из 8", Last());
        vm.FocusResidentCommand.Execute(null); Assert.Contains("не выбран", Last());
        vm.PreferenceCommand.Execute("Car"); Assert.Contains("не выбран", Last());
        vm.SelectedResident = vm.Residents.Single(r => r.Id == city.Mother.Id);
        var before = city.Mother.Preference; vm.PreferenceCommand.Execute("Car");
        Assert.Equal(before, city.Mother.Preference); Assert.Contains("нет личного автомобиля", Last());
        vm.SpeedCommand.Execute("3"); Assert.Contains("Допустимые скорости", Last()); Assert.Equal(1, city.World.Clock.Speed);
        city.World.Roads.RemoveAll(r => r.Cell == new RoadCell(25, 10)); city.World.RebuildRoadNetwork();
        vm.BeginRoute(TravelMode.Vehicle); vm.SelectRouteCell(new(10, 10)); vm.SelectRouteCell(new(30, 10));
        Assert.Contains("Нет разрешённого", Last());
        vm.BusLineCommand.Execute(null); Assert.Contains("Нет автомобильного пути", Last()); Assert.Empty(city.World.City.BusLines);
        vm.Attach(TestWorld.Create()); vm.BusLineCommand.Execute(null); Assert.Contains("минимум два здания", Last());
    }

    [Fact]
    public void CommandsWithRejectionRemainClickableButNeverExecuteGuardedAction()
    {
        int mutations = 0, rejections = 0;
        var command = new RelayCommand(() => mutations++, () => false, () => rejections++);
        Assert.True(command.CanExecute(null)); command.Execute(null);
        var asyncCommand = new AsyncRelayCommand(() => { mutations++; return Task.CompletedTask; }, () => false, () => rejections++);
        Assert.True(asyncCommand.CanExecute(null)); asyncCommand.Execute(null);
        Assert.Equal(0, mutations); Assert.Equal(2, rejections);
    }
}
