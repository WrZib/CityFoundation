using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CityFoundation.Rendering;
using Library.Models;
using Library.Population;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public class IsometricRenderingTests
{
    [Fact]
    public void ProjectionPreservesWorldCoordinatesAndUprightSpriteDimensions()
    {
        var matrix = IsometricProjection.GroundMatrix(2560); var inverse = matrix; inverse.Invert();
        foreach (var point in new[] { new Point(), new Point(1, 1), new Point(2560, 2560), new Point(63.125, 1024.75) })
        {
            var restored = inverse.Transform(matrix.Transform(point));
            Assert.InRange((restored - point).Length, 0, .0000001);
        }
        var upright = Matrix.Multiply(IsometricProjection.UprightMatrix, IsometricProjection.GroundMatrix(0));
        Assert.InRange(Math.Abs(upright.M11 - 1) + Math.Abs(upright.M22 - 1) + Math.Abs(upright.M12) + Math.Abs(upright.M21), 0, .0000001);
        var extent = IsometricProjection.Extent(2560, 2560);
        Assert.InRange(Math.Abs(extent.Width - 4434.050067376326), 0, .0000001);
        Assert.Equal(2560, extent.Height);
    }

    [Fact]
    public void ProjectedConstructionPickingAndPainterlySceneRenderTogether()
    {
        OnSta(() =>
        {
            var world = Landscape();
            var viewport = new Canvas { Width = 1100, Height = 760, Background = new SolidColorBrush(Color.FromRgb(74, 100, 103)) };
            var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(1100, 760)); viewport.Arrange(new Rect(0, 0, 1100, 760));
            using var renderer = new WorldMapRenderer(viewport, content, useTerrainMesh: false);
            Complete(renderer.SetWorldAsync(world));
            foreach (double zoom in new[] { 1.0, 6.0, 24.0 })
            {
                renderer.FocusPosition(new(101, 102), zoom);
                foreach (var cell in new[] { new RoadCell(96, 100), new RoadCell(103, 100), new RoadCell(104, 106), new RoadCell(100, 99) })
                {
                    var ground = new Point((cell.X + .5) * 2.5, (cell.Y + .5) * 2.5);
                    var screen = renderer.GroundToView(ground);
                    Assert.Equal(cell, renderer.PickConstructionCell(screen));
                    Assert.InRange((renderer.ViewToGround(screen) - ground).Length, 0, .000001);
                }
            }
            renderer.FocusPosition(new(101, 102), 19);
            renderer.RefreshCity(world.City.Residents.First().Id, null);
            viewport.UpdateLayout();
            var image = new RenderTargetBitmap(1100, 760, 96, 96, PixelFormats.Pbgra32); image.Render(viewport);
            Save(image, "painterly-isometric.png");
        });
    }

    [Fact]
    public void ActorsCrossBehindAndInFrontOfBuildingsWithoutRebuildingTheirSprites()
    {
        OnSta(() =>
        {
            var world = new World();
            world.City.Buildings.Add(new CityBuilding { Id = Guid.NewGuid(), Kind = BuildingKind.Home, Cell = new(5, 5) });
            var resident = new Resident { Id = Guid.NewGuid(), Activity = ResidentActivity.Walking, Position = new(4, 4) };
            world.City.Residents.Add(resident);
            var layer = new CityMapLayer(world, 10); layer.Refresh(null, null);
            var behind = (DrawingVisual)VisualTreeHelper.GetChild(layer, 3);
            var drawing = behind.Drawing;
            Assert.Equal(resident.Id, layer.PickResident(new Point(behind.Transform.Value.OffsetX, behind.Transform.Value.OffsetY)));
            resident.Position = new(7, 7); layer.Refresh(null, null);
            Assert.Same(behind, VisualTreeHelper.GetChild(layer, 4));
            Assert.Equal(drawing.Bounds, behind.Drawing.Bounds);
            // Clicking the raised roof maps to the building instead of an unrelated ground cell.
            var roofPoint = IsometricProjection.UprightMatrix.Transform(new Point(0, -3));
            roofPoint.Offset(55, 55); Assert.Equal(new RoadCell(5, 5), layer.PickBuilding(roofPoint));
        });
    }

    [Fact]
    public void TerrainPigmentIsDeterministicAndHasNoTileBoundaryStripe()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create(); var tile = world.Tiles[0, 0];
            world.Width = 2; world.Tiles = new WorldTile[2, 1]; world.Tiles[0, 0] = tile;
            world.Tiles[1, 0] = new WorldTile(1, 0) { Chunks = tile.Chunks };
            var left = PainterlyTerrain.CreateTile(world, tile, CancellationToken.None);
            var right = PainterlyTerrain.CreateTile(world, world.Tiles[1, 0], CancellationToken.None);
            var repeat = PainterlyTerrain.CreateTile(world, tile, CancellationToken.None);
            var a = new byte[1024 * 3]; var b = new byte[a.Length]; var c = new byte[a.Length];
            left.CopyPixels(new Int32Rect(1023, 0, 1, 1024), a, 3, 0);
            right.CopyPixels(new Int32Rect(0, 0, 1, 1024), b, 3, 0);
            repeat.CopyPixels(new Int32Rect(1023, 0, 1, 1024), c, 3, 0);
            Assert.Equal(a, c);
            Assert.True(a.Zip(b).Max(pair => Math.Abs(pair.First - pair.Second)) < 6, "Terrain strokes create a visible seam at the tile boundary.");
            Assert.True(a.Distinct().Count() > 20, "Terrain is a flat biome colour instead of textured pigment.");
            var paddedLeft = PainterlyTerrain.CreateTile(world, tile, CancellationToken.None, padding: 1);
            var paddedRight = PainterlyTerrain.CreateTile(world, world.Tiles[1, 0], CancellationToken.None, padding: 1);
            var edgeLeft = new byte[1026 * 6]; var edgeRight = new byte[edgeLeft.Length];
            paddedLeft.CopyPixels(new Int32Rect(1024, 0, 2, 1026), edgeLeft, 6, 0);
            paddedRight.CopyPixels(new Int32Rect(0, 0, 2, 1026), edgeRight, 6, 0);
            Assert.Equal(edgeLeft, edgeRight);
        });
    }

    private static World Landscape()
    {
        var world = TestWorld.Create();
        foreach (var chunk in world.Tiles[0, 0].Chunks)
        for (int x = 0; x < 64; x++) for (int y = 0; y < 64; y++)
        {
            int gx = chunk.X * 64 + x, gy = chunk.Y * 64 + y;
            double lake = Math.Pow((gx - 650) / 100.0, 2) + Math.Pow((gy - 470) / 160.0, 2);
            bool forest = Math.Pow((gx - 420) / 150.0, 2) + Math.Pow((gy - 620) / 120.0, 2) < 1;
            chunk.Cells[x, y] = lake < 1 ? new(-3 - (float)((1 - lake) * 12), TerrainType.Water)
                : new((float)(80 + gx * .015 + gy * .02 + Math.Sin(gx / 90.0) * 4), forest ? TerrainType.Forest : TerrainType.Plains, 3, true);
        }
        for (int x = 85; x <= 115; x++) world.Roads.Add(new(new(x, 100), RoadType.Ordinary, RoadDirection.TwoWay, x == 104 ? RoadAxis.Cross : RoadAxis.Horizontal));
        for (int y = 93; y <= 110; y++) if (y != 100) world.Roads.Add(new(new(104, y), RoadType.Dirt, RoadDirection.TwoWay, RoadAxis.Vertical));
        world.RebuildRoadNetwork();
        var builder = new CityBuildingService();
        foreach (int x in new[] { 94, 96, 98, 100, 102, 106, 108 }) builder.Place(world, new(x, 99), BuildingKind.Home);
        builder.Place(world, new(96, 101), BuildingKind.School); builder.Place(world, new(100, 101), BuildingKind.Workplace);
        builder.Place(world, new(105, 97), BuildingKind.College); builder.Place(world, new(105, 105), BuildingKind.University);
        new PopulationService().SettleFamily(world, world.City.Buildings[0].Id);
        int index = 0;
        foreach (var person in world.City.Residents) { person.Activity = ResidentActivity.Walking; person.Position = new(96.2 + index++ * .8, 100.5); }
        world.City.Vehicles.Add(new Vehicle { Id = Guid.NewGuid(), Kind = VehicleKind.Bus, Position = new(102.4, 100.5), HeadingX = 1 });
        return world;
    }
    private static void Complete(Task task)
    {
        var frame = new DispatcherFrame(); var dispatcher = Dispatcher.CurrentDispatcher;
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        timeout.Tick += (_, _) => frame.Continue = false; timeout.Start();
        task.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)));
        Dispatcher.PushFrame(frame); timeout.Stop(); Assert.True(task.IsCompleted, "Isometric rendering timed out."); task.GetAwaiter().GetResult();
    }
    private static void Save(BitmapSource source, string name)
    {
        string? path = Environment.GetEnvironmentVariable("CITY_PREVIEW_DIR"); if (string.IsNullOrEmpty(path)) return;
        Directory.CreateDirectory(path); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(source));
        using var file = File.Create(Path.Combine(path, name)); encoder.Save(file);
    }
    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { failure = ex; } finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); Assert.True(thread.Join(TimeSpan.FromSeconds(35)));
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
