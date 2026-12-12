
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CityFoundation.Rendering;
using Library.Models;
using Xunit;

namespace Library.Tests;

public class NatureObjectsMapLayerTests
{
    [Fact]
    public void Refresh_EmptyWorld_ProducesEmptyDrawing()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var layer = new NatureObjectsMapLayer(world, 10);

            var bounds = GetDrawingBounds(layer);

            Assert.True(bounds.IsEmpty);
        });
    }

    [Fact]
    public void Refresh_DrawsParkAtCorrectPosition()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var service = new NaturePlacementService(world);

            service.PlacePark(2, 3, 4, 5);

            var layer = new NatureObjectsMapLayer(world, 10);
            var bounds = GetDrawingBounds(layer);

            Assert.False(bounds.IsEmpty);
            Assert.True(bounds.Left <= 20);
            Assert.True(bounds.Top <= 30);
            Assert.True(bounds.Right >= 60);
            Assert.True(bounds.Bottom >= 80);
        });
    }

    [Fact]
    public void Refresh_DrawsGreeneryAtCorrectPosition()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var service = new NaturePlacementService(world);

            service.PlaceGreenery(3, 4, 2, 3);

            var layer = new NatureObjectsMapLayer(world, 10);
            var bounds = GetDrawingBounds(layer);

            Assert.False(bounds.IsEmpty);
            Assert.True(bounds.Left <= 30);
            Assert.True(bounds.Top <= 40);
            Assert.True(bounds.Right >= 50);
            Assert.True(bounds.Bottom >= 70);
        });
    }

    [Fact]
    public void Refresh_DrawsPondAtCorrectPosition()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var service = new NaturePlacementService(world);

            service.PlacePond(4, 5, 3, 2, 2);

            var layer = new NatureObjectsMapLayer(world, 10);
            var bounds = GetDrawingBounds(layer);

            Assert.False(bounds.IsEmpty);
            Assert.True(bounds.Left <= 40);
            Assert.True(bounds.Top <= 50);
            Assert.True(bounds.Right >= 70);
            Assert.True(bounds.Bottom >= 70);
        });
    }

    [Fact]
    public void Refresh_DrawsBicyclePathAtCorrectPosition()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var service = new NaturePlacementService(world);

            service.PlaceBicyclePath(5, 6, 4, 2, true);

            var layer = new NatureObjectsMapLayer(world, 10);
            var bounds = GetDrawingBounds(layer);

            Assert.False(bounds.IsEmpty);
            Assert.True(bounds.Left <= 50);
            Assert.True(bounds.Top <= 60);
            Assert.True(bounds.Right >= 90);
            Assert.True(bounds.Bottom >= 80);
        });
    }

    [Fact]
    public void Refresh_UpdatesDrawingAfterAddingNatureObject()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var layer = new NatureObjectsMapLayer(world, 10);

            Assert.True(GetDrawingBounds(layer).IsEmpty);

            var service = new NaturePlacementService(world);
            service.PlacePark(2, 3, 3, 3);

            layer.Refresh();

            var bounds = GetDrawingBounds(layer);

            Assert.False(bounds.IsEmpty);
            Assert.True(bounds.Left <= 20);
            Assert.True(bounds.Top <= 30);
            Assert.True(bounds.Right >= 50);
            Assert.True(bounds.Bottom >= 60);
        });
    }

    [Fact]
    public void Refresh_RemovesDrawingAfterNatureObjectRemoval()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var service = new NaturePlacementService(world);

            var park = service.PlacePark(2, 3, 3, 3);
            var layer = new NatureObjectsMapLayer(world, 10);

            Assert.False(GetDrawingBounds(layer).IsEmpty);

            world.Parks.Remove(park);
            layer.Refresh();

            Assert.True(GetDrawingBounds(layer).IsEmpty);
        });
    }

    [Fact]
    public void Refresh_DrawsAllNatureObjectTypesTogether()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var service = new NaturePlacementService(world);

            service.PlacePark(1, 1, 2, 2);
            service.PlaceBicyclePath(5, 1, 3, 1, true);
            service.PlaceGreenery(1, 5, 2, 2);
            service.PlacePond(5, 5, 2, 2, 2);

            var layer = new NatureObjectsMapLayer(world, 10);
            var bounds = GetDrawingBounds(layer);

            Assert.False(bounds.IsEmpty);

            Assert.True(bounds.Left <= 10);
            Assert.True(bounds.Top <= 10);
            Assert.True(bounds.Right >= 80);
            Assert.True(bounds.Bottom >= 70);
        });
    }

    private static Rect GetDrawingBounds(NatureObjectsMapLayer layer)
    {
        if (VisualTreeHelper.GetChildrenCount(layer) == 0)
            return Rect.Empty;

        var drawing = VisualTreeHelper.GetChild(layer, 0) as DrawingVisual;

        return drawing?.Drawing?.Bounds ?? Rect.Empty;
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

        Assert.True(thread.Join(TimeSpan.FromSeconds(15)));

        if (failure != null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
