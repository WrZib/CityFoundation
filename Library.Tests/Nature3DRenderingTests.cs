
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using CityFoundation.Rendering;
using Library.Models;
using Xunit;

namespace Library.Tests;

public class Nature3DRenderingTests
{
    [Fact]
    public void RefreshNatureObjects_DrawsAllPlacedTreeTypes()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var renderer = CreateRenderer(world);
            var scene = renderer.MeshScene!;
            var natureVisual = (ModelVisual3D)scene.View.Children[3];

            int initialCount = CountGeometries(natureVisual.Content);

            var service = new NaturePlacementService(world);

            service.PlaceTree(90, 90, TreeModelType.Spruce);
            scene.RefreshNatureObjects();

            int spruceCount = CountGeometries(natureVisual.Content);
            Assert.True(spruceCount > initialCount,
                "Ель не появилась в 3D-сцене.");

            service.PlaceTree(92, 90, TreeModelType.Deciduous);
            scene.RefreshNatureObjects();

            int deciduousCount = CountGeometries(natureVisual.Content);
            Assert.True(deciduousCount > spruceCount,
                "Лиственное дерево не появилось в 3D-сцене.");

            service.PlaceTree(94, 90, TreeModelType.Poplar);
            scene.RefreshNatureObjects();

            int poplarCount = CountGeometries(natureVisual.Content);
            Assert.True(poplarCount > deciduousCount,
                "Тополь не появился в 3D-сцене.");
        });
    }

    [Fact]
    public void RefreshNatureObjects_DrawsAllPlacedNatureAreas()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var renderer = CreateRenderer(world);
            var scene = renderer.MeshScene!;
            var natureVisual = (ModelVisual3D)scene.View.Children[3];

            int initialCount = CountGeometries(natureVisual.Content);

            var service = new NaturePlacementService(world);

            service.PlacePark(90, 90, 3, 3);
            scene.RefreshNatureObjects();

            int parkCount = CountGeometries(natureVisual.Content);
            Assert.True(parkCount > initialCount,
                "Парк не появился в 3D-сцене.");

            service.PlaceBicyclePath(95, 90, 3, 1, true);
            scene.RefreshNatureObjects();

            int pathCount = CountGeometries(natureVisual.Content);
            Assert.True(pathCount > parkCount,
                "Велодорожка не появилась в 3D-сцене.");

            service.PlaceGreenery(90, 95, 3, 3);
            scene.RefreshNatureObjects();

            int greeneryCount = CountGeometries(natureVisual.Content);
            Assert.True(greeneryCount > pathCount,
                "Озеленение не появилось в 3D-сцене.");

            service.PlacePond(95, 95, 3, 3, 2);
            scene.RefreshNatureObjects();

            int pondCount = CountGeometries(natureVisual.Content);
            Assert.True(pondCount > greeneryCount,
                "Пруд не появился в 3D-сцене.");
        });
    }

    [Fact]
    public void RefreshNatureObjects_RemovesTreeFrom3DScene()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var renderer = CreateRenderer(world);
            var scene = renderer.MeshScene!;
            var natureVisual = (ModelVisual3D)scene.View.Children[3];

            var service = new NaturePlacementService(world);

            var tree = service.PlaceTree(
                90, 90, TreeModelType.Spruce);

            scene.RefreshNatureObjects();

            int countWithTree =
                CountGeometries(natureVisual.Content);

            world.PlacedTrees.Remove(tree);
            scene.RefreshNatureObjects();

            int countWithoutTree =
                CountGeometries(natureVisual.Content);

            Assert.True(
                countWithoutTree < countWithTree,
                "После удаления дерева его геометрия осталась в 3D-сцене.");
        });
    }

    [Fact]
    public void RefreshNatureObjects_RemovesAllNatureAreasFrom3DScene()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var renderer = CreateRenderer(world);
            var scene = renderer.MeshScene!;
            var natureVisual = (ModelVisual3D)scene.View.Children[3];

            var service = new NaturePlacementService(world);

            var park = service.PlacePark(90, 90, 3, 3);
            var path = service.PlaceBicyclePath(95, 90, 3, 1, true);
            var greenery = service.PlaceGreenery(90, 95, 3, 3);
            var pond = service.PlacePond(95, 95, 3, 3, 2);

            scene.RefreshNatureObjects();

            int countWithObjects =
                CountGeometries(natureVisual.Content);

            world.Parks.Remove(park);
            scene.RefreshNatureObjects();

            int countWithoutPark =
                CountGeometries(natureVisual.Content);

            Assert.True(countWithoutPark < countWithObjects,
                "После удаления парка его геометрия осталась в сцене.");

            world.BicyclePaths.Remove(path);
            scene.RefreshNatureObjects();

            int countWithoutPath =
                CountGeometries(natureVisual.Content);

            Assert.True(countWithoutPath < countWithoutPark,
                "После удаления велодорожки её геометрия осталась в сцене.");

            world.GreeneryAreas.Remove(greenery);
            scene.RefreshNatureObjects();

            int countWithoutGreenery =
                CountGeometries(natureVisual.Content);

            Assert.True(countWithoutGreenery < countWithoutPath,
                "После удаления озеленения его геометрия осталась в сцене.");

            world.Ponds.Remove(pond);
            scene.RefreshNatureObjects();

            int countWithoutPond =
                CountGeometries(natureVisual.Content);

            Assert.True(countWithoutPond < countWithoutGreenery,
                "После удаления пруда его геометрия осталась в сцене.");
        });
    }

    private static WorldMapRenderer CreateRenderer(World world)
    {
        var viewport = new Canvas
        {
            Width = 640,
            Height = 480
        };

        var content = new Canvas();
        viewport.Children.Add(content);

        viewport.Measure(new Size(640, 480));
        viewport.Arrange(new Rect(0, 0, 640, 480));

        var renderer = new WorldMapRenderer(viewport, content);

        Complete(renderer.SetWorldAsync(world));

        renderer.FocusPosition(new(90, 90), 12);
        Complete(renderer.WaitForTerrainAsync());

        return renderer;
    }

    private static int CountGeometries(Model3D? model)
    {
        if (model == null)
            return 0;

        if (model is GeometryModel3D)
            return 1;

        if (model is Model3DGroup group)
            return group.Children.Sum(CountGeometries);

        return 0;
    }

    private static void Complete(Task task)
    {
        if (task.IsCompleted)
        {
            task.GetAwaiter().GetResult();
            return;
        }

        var frame = new DispatcherFrame();
        var dispatcher = Dispatcher.CurrentDispatcher;

        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(55)
        };

        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();

        task.ContinueWith(_ =>
            dispatcher.BeginInvoke(
                new Action(() => frame.Continue = false)));

        Dispatcher.PushFrame(frame);
        timer.Stop();

        Assert.True(task.IsCompleted,
            "Операция построения 3D-сцены превысила время ожидания.");

        task.GetAwaiter().GetResult();
    }

    private static void OnSta(Action action)
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        })
        {
            IsBackground = true
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(110)),
            "3D-тест превысил время ожидания.");

        if (failure != null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
