using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CityFoundation;
using CityFoundation.ViewModels;
using Library.Commerce;
using Library.ConstructionIndustry;
using Library.Models;
using Library.Persistence;
using Library.Population;
using Library.Simulation;
using Xunit;

namespace Library.Tests;

[Collection("WPF XAML resources")]
public class EconomyInterfaceTests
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
    public void ToolbarContainsCommerceAndConstructionCategories()
    {
        OnSta(() =>
        {
            var world = CreateWorld();
            var window = new MainWindow(world);
            ((MainViewModel)window.DataContext).Attach(world);
            var root = Layout(window, 1280, 800);
            Button Category(string tag) => Visuals<Button>(root).Single(b => Equals(b.Tag, tag));

            //открываем раздел коммерции и проверяем его инструменты
            Category("Commerce").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout(window, 1280, 800);
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Content, "Построить магазин"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "COM_Cafe"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "COM_Gas"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "COM_List"));

            //открываем раздел строительной промышленности
            Category("ConstructionIndustry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout(window, 1280, 800);
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Content, "Цементный завод"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "CON_Concrete"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "CON_Brick"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "CON_Company"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "CON_List"));
            window.Content = null;
        });
    }

    [Fact]
    public void BothModules_WorkInOneCityAndSurviveSaveLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"economy-{Guid.NewGuid():N}.sav");
        try
        {
            var world = CreateWorld();
            var commerce = new CommerceService().Place(world, new RoadCell(12, 11), CommerceType.Shop);
            var construction = new ConstructionIndustryService();
            var cement = construction.Place(world, new RoadCell(14, 11), ConstructionFacilityType.CementPlant);
            var concrete = construction.Place(world, new RoadCell(16, 11), ConstructionFacilityType.ConcretePlant);
            var company = construction.Place(world, new RoadCell(18, 11), ConstructionFacilityType.ConstructionCompany);
            var engine = CitySimulation.Create(world);

            //за два часа магазин успевает продать товар, а заводы — выпустить материалы
            engine.AdvanceGameTime(TimeSpan.FromHours(2));

            Assert.True(commerce.Revenue > 0);
            Assert.True(world.City.ConstructionIndustry.Materials[BuildingMaterialType.Cement] > 0);
            Assert.True(cement.ProducedTotal > 0);
            Assert.True(concrete.ProducedTotal > 0);
            Assert.Equal(0, company.ProducedTotal, 3);

            var saves = new WorldSaveService();
            saves.Save(world, path);
            var restored = saves.Load(path);

            Assert.Single(restored.City.Commerce.Facilities);
            Assert.Equal(3, restored.City.ConstructionIndustry.Facilities.Count);
            Assert.Equal(commerce.Revenue, restored.City.Commerce.Facilities[0].Revenue, 3);
            Assert.Equal(world.City.ConstructionIndustry.Materials[BuildingMaterialType.Cement],
                restored.City.ConstructionIndustry.Materials[BuildingMaterialType.Cement], 3);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Поток интерфейса не завершился вовремя.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static FrameworkElement Layout(Window window, int width, int height)
    {
        var root = (FrameworkElement)window.Content;
        Arrange(root, width, height);
        return root;
    }

    private static void Arrange(FrameworkElement root, int width, int height)
    {
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        foreach (var grid in Visuals<DataGrid>(root)) grid.InvalidateMeasure();
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
    }

    private static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
