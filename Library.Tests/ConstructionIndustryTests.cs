using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CityFoundation;
using CityFoundation.ViewModels;
using Library.ConstructionIndustry;
using Library.Finance;
using Library.Integration;
using Library.Models;
using Library.Persistence;
using Library.Population;
using Library.Simulation;
using Xunit;

namespace Library.Tests;

public class ConstructionIndustryTests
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
    public void PlaceFacilities_DeductMoneyAndSetKindsAndWorkplaces()
    {
        var world = CreateWorld();
        var service = new ConstructionIndustryService();
        var cement = service.Place(world, new RoadCell(12, 11), ConstructionFacilityType.CementPlant);
        var concrete = service.Place(world, new RoadCell(14, 11), ConstructionFacilityType.ConcretePlant);
        var brick = service.Place(world, new RoadCell(16, 11), ConstructionFacilityType.BrickFactory);
        var company = service.Place(world, new RoadCell(18, 11), ConstructionFacilityType.ConstructionCompany);

        Assert.Equal(BuildingKind.CementPlant, world.City.Buildings.Single(b => b.Id == cement.BuildingId).Kind);
        Assert.Equal(BuildingKind.ConcretePlant, world.City.Buildings.Single(b => b.Id == concrete.BuildingId).Kind);
        Assert.Equal(BuildingKind.BrickFactory, world.City.Buildings.Single(b => b.Id == brick.BuildingId).Kind);
        Assert.Equal(BuildingKind.ConstructionCompany, world.City.Buildings.Single(b => b.Id == company.BuildingId).Kind);

        Assert.Equal(12, world.City.Buildings.Single(b => b.Id == cement.BuildingId).Capacity);
        Assert.Equal(10, world.City.Buildings.Single(b => b.Id == concrete.BuildingId).Capacity);
        Assert.Equal(10, world.City.Buildings.Single(b => b.Id == brick.BuildingId).Capacity);
        Assert.Equal(15, world.City.Buildings.Single(b => b.Id == company.BuildingId).Capacity);

        //все предприятия должны быть рабочими местами
        var sites = world.ActivitySites.GetSites(world).ToDictionary(s => s.Id);
        foreach (var facility in new[] { cement, concrete, brick, company })
            Assert.Equal(ActivitySiteKind.Work, sites[facility.BuildingId].Kind);

        Assert.Equal(1_000_000m - 35_000m - 30_000m - 25_000m - 20_000m, world.City.Finance.Balance);
        Assert.Equal(4, ConstructionIndustryService.DescribeFacilities(world).Count);
    }

    [Fact]
    public void CementAndBrickPlants_ProduceMaterialsEachHour()
    {
        var world = CreateWorld();
        var service = new ConstructionIndustryService();
        var cement = service.Place(world, new RoadCell(12, 11), ConstructionFacilityType.CementPlant);
        var brick = service.Place(world, new RoadCell(14, 11), ConstructionFacilityType.BrickFactory);
        var engine = CitySimulation.Create(world);

        engine.AdvanceGameTime(TimeSpan.FromHours(1));

        var materials = world.City.ConstructionIndustry.Materials;
        Assert.Equal(1.0, materials[BuildingMaterialType.Cement], 3);
        Assert.Equal(1.25, materials[BuildingMaterialType.Brick], 3);
        Assert.Equal(1.0, cement.ProducedTotal, 3);
        Assert.Equal(1.25, brick.ProducedTotal, 3);
        Assert.Equal(2.25, world.City.ConstructionIndustry.TotalProduced, 3);
    }

    [Fact]
    public void ConcretePlant_NeedsCementFromWarehouse()
    {
        var world = CreateWorld();
        var service = new ConstructionIndustryService();
        service.Place(world, new RoadCell(12, 11), ConstructionFacilityType.ConcretePlant);
        var state = world.City.ConstructionIndustry;
        var engine = CitySimulation.Create(world);

        //без цемента бетонный завод не выпускает продукцию
        engine.AdvanceGameTime(TimeSpan.FromHours(1));
        Assert.Equal(0, state.Materials.GetValueOrDefault(BuildingMaterialType.Concrete), 3);

        //после появления цемента завод начинает работу и тратит сырьё
        state.Materials[BuildingMaterialType.Cement] = 10;
        engine.AdvanceGameTime(TimeSpan.FromHours(1));
        Assert.Equal(1.0, state.Materials[BuildingMaterialType.Concrete], 3);
        Assert.Equal(9.5, state.Materials[BuildingMaterialType.Cement], 3);
    }

    [Fact]
    public void DisabledFacility_DoesNotProduce()
    {
        var world = CreateWorld();
        var service = new ConstructionIndustryService();
        var facility = service.Place(world, new RoadCell(12, 11), ConstructionFacilityType.CementPlant);
        service.SetEnabled(world, facility.BuildingId, false);
        var engine = CitySimulation.Create(world);

        engine.AdvanceGameTime(TimeSpan.FromHours(1));

        Assert.Equal(0, facility.ProducedTotal, 3);
        Assert.False(world.City.ConstructionIndustry.Materials.ContainsKey(BuildingMaterialType.Cement));
    }

    [Fact]
    public void CreateProject_RequiresAndConsumesMaterials()
    {
        var world = CreateWorld();
        var service = new ConstructionIndustryService();
        var state = world.City.ConstructionIndustry;
        Assert.Throws<InvalidOperationException>(() =>
            service.CreateProject(world, ConstructionProjectType.ResidentialHouse));

        state.Materials[BuildingMaterialType.Concrete] = 8;
        state.Materials[BuildingMaterialType.Brick] = 12;
        var project = service.CreateProject(world, ConstructionProjectType.ResidentialHouse);

        Assert.Equal(0, state.Materials[BuildingMaterialType.Concrete], 3);
        Assert.Equal(0, state.Materials[BuildingMaterialType.Brick], 3);
        Assert.Equal(ConstructionProjectStatus.InProgress, project.Status);
        Assert.Equal(50, project.RequiredWork, 3);
        Assert.Equal(30_000m, project.Reward);
        Assert.Contains(state.History, h => h.Kind == "Проект");
        Assert.Single(ConstructionIndustryService.DescribeProjects(world));
        //на те же материалы второй проект уже не создать
        Assert.Throws<InvalidOperationException>(() =>
            service.CreateProject(world, ConstructionProjectType.ResidentialHouse));
    }

    [Fact]
    public void ConstructionCompany_CompletesProjectAndCreditsReward()
    {
        var world = CreateWorld();
        var service = new ConstructionIndustryService();
        service.Place(world, new RoadCell(12, 11), ConstructionFacilityType.ConstructionCompany);
        var state = world.City.ConstructionIndustry;
        state.Materials[BuildingMaterialType.Concrete] = 8;
        state.Materials[BuildingMaterialType.Brick] = 12;
        var project = service.CreateProject(world, ConstructionProjectType.ResidentialHouse);
        var engine = CitySimulation.Create(world);

        //без сотрудников организация работает с половинной эффективностью: 5 единиц работы в час
        engine.AdvanceGameTime(TimeSpan.FromHours(10));

        Assert.Equal(ConstructionProjectStatus.Completed, project.Status);
        Assert.Equal(50, project.Progress, 3);
        Assert.NotNull(project.CompletedAt);
        Assert.Equal(1, state.ProjectsCompleted);
        Assert.Contains(world.City.Finance.Transactions, t =>
            t.Type == TransactionType.Income && t.Amount == 30_000m && t.Description.Contains("Сдача проекта"));
    }

    [Fact]
    public void ProjectWithoutCompany_DoesNotProgress()
    {
        var world = CreateWorld();
        var service = new ConstructionIndustryService();
        var state = world.City.ConstructionIndustry;
        state.Materials[BuildingMaterialType.Cement] = 10;
        state.Materials[BuildingMaterialType.Concrete] = 10;
        var project = service.CreateProject(world, ConstructionProjectType.Infrastructure);
        var engine = CitySimulation.Create(world);

        engine.AdvanceGameTime(TimeSpan.FromHours(3));

        Assert.Equal(0, project.Progress, 3);
        Assert.Equal(ConstructionProjectStatus.InProgress, project.Status);
    }

    [Fact]
    public void CancelProject_MarksProjectCancelled()
    {
        var world = CreateWorld();
        var service = new ConstructionIndustryService();
        var state = world.City.ConstructionIndustry;
        state.Materials[BuildingMaterialType.Concrete] = 8;
        state.Materials[BuildingMaterialType.Brick] = 12;
        var project = service.CreateProject(world, ConstructionProjectType.ResidentialHouse);

        service.CancelProject(world, project.Id);

        Assert.Equal(ConstructionProjectStatus.Cancelled, project.Status);
        Assert.NotNull(project.CompletedAt);
        Assert.Throws<InvalidOperationException>(() => service.CancelProject(world, project.Id));
    }

    [Fact]
    public void RemoveBuilding_CleansConstructionFacility()
    {
        var world = CreateWorld();
        var facility = new ConstructionIndustryService().Place(world, new RoadCell(12, 11), ConstructionFacilityType.BrickFactory);

        new CityBuildingService().Remove(world, facility.BuildingId);

        Assert.Null(ConstructionIndustryService.Find(world, facility.BuildingId));
        Assert.Empty(world.City.ConstructionIndustry.Facilities);
        Assert.Empty(world.City.Buildings);
    }

    [Fact]
    public void SaveLoad_PreservesConstructionState()
    {
        string path = Path.Combine(Path.GetTempPath(), $"construction-{Guid.NewGuid():N}.sav");
        try
        {
            var world = CreateWorld();
            var service = new ConstructionIndustryService();
            service.Place(world, new RoadCell(12, 11), ConstructionFacilityType.CementPlant);
            service.Place(world, new RoadCell(14, 11), ConstructionFacilityType.ConstructionCompany);
            var state = world.City.ConstructionIndustry;
            state.Materials[BuildingMaterialType.Concrete] = 8;
            state.Materials[BuildingMaterialType.Brick] = 12;
            var project = service.CreateProject(world, ConstructionProjectType.ResidentialHouse);
            CitySimulation.Create(world).AdvanceGameTime(TimeSpan.FromHours(3));

            var saves = new WorldSaveService();
            saves.Save(world, path);
            var restored = saves.Load(path);
            var restoredState = restored.City.ConstructionIndustry;

            Assert.Equal(2, restoredState.Facilities.Count);
            Assert.Equal(state.Materials[BuildingMaterialType.Cement], restoredState.Materials[BuildingMaterialType.Cement], 3);
            var restoredProject = restoredState.Projects.Single(p => p.Id == project.Id);
            Assert.Equal(project.Status, restoredProject.Status);
            Assert.Equal(project.Progress, restoredProject.Progress, 3);
            Assert.Equal(state.TotalProduced, restoredState.TotalProduced, 3);
            Assert.Equal(state.History.Count, restoredState.History.Count);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void ConstructionWindows_ShowFacilityAndProjectData()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var world = CreateWorld();
                var service = new ConstructionIndustryService();
                var cement = service.Place(world, new RoadCell(12, 11), ConstructionFacilityType.CementPlant);
                service.Place(world, new RoadCell(14, 11), ConstructionFacilityType.ConstructionCompany);
                var state = world.City.ConstructionIndustry;
                state.Materials[BuildingMaterialType.Concrete] = 8;
                state.Materials[BuildingMaterialType.Brick] = 12;
                service.CreateProject(world, ConstructionProjectType.ResidentialHouse);
                var viewModel = new MainViewModel();
                viewModel.Attach(world);

                var manager = new ConstructionWindow(null!, world, _ => { }, _ => { }, _ => { }, _ => { });
                var card = new ConstructionFacilityCardWindow(null!, viewModel, cement.BuildingId);

                //размещаем окна, чтобы таблицы и карточка заполнились данными
                var managerRoot = (FrameworkElement)manager.Content;
                managerRoot.Measure(new Size(980, 700));
                managerRoot.Arrange(new Rect(0, 0, 980, 700));
                managerRoot.UpdateLayout();
                var cardRoot = (FrameworkElement)card.Content;
                cardRoot.Measure(new Size(560, 430));
                cardRoot.Arrange(new Rect(0, 0, 560, 430));
                cardRoot.UpdateLayout();

                var grids = Visuals<DataGrid>(managerRoot).ToList();
                Assert.Equal(2, grids.Count);
                Assert.Equal(2, grids[0].Items.Cast<object>().Count());
                Assert.Single(grids[1].Items.Cast<object>());
                Assert.Contains(Visuals<TextBlock>(cardRoot), t => t.Text.StartsWith("Цементный завод"));
                manager.Close();
                card.Close();
            }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Окно стройиндустрии не успело открыться.");
        if (failure != null) throw new Exception("Ошибка окна стройиндустрии", failure);
    }

    //обходит визуальное дерево и возвращает элементы нужного типа
    private static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    [Fact]
    public void Save_RejectsFacilityWithWrongBuildingKind()
    {
        string path = Path.Combine(Path.GetTempPath(), $"construction-{Guid.NewGuid():N}.sav");
        try
        {
            var world = CreateWorld();
            var facility = new ConstructionIndustryService().Place(world, new RoadCell(12, 11), ConstructionFacilityType.BrickFactory);
            facility.Type = ConstructionFacilityType.CementPlant;

            var saves = new WorldSaveService();
            Assert.Throws<InvalidDataException>(() => saves.Save(world, path));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
