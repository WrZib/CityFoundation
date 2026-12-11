using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using CityFoundation.Rendering;
using Library.Models;
using Library.Generation;
using Library.Industry;
using Library.Population;
using Library.Terrain;
using Library.Transport;
using Xunit;
using Xunit.Abstractions;

namespace Library.Tests;

public class TerrainMeshTests(ITestOutputHelper output)
{
    [Fact]
    public void PlanarTerrainUsesFewFacesAndKeepsSharedBoundaries()
    {
        var world = TestWorld.Create();
        for (int x = 0; x < 384; x++) for (int y = 0; y < 256; y++) TestWorld.SetCell(world, x, y, new(30 + x * .0625f + y * .03125f, TerrainType.Plains, 4, true));
        var field = new TerrainHeightField(world); var a = TerrainMeshBuilder.Build(field, 0, 0, 1); var b = TerrainMeshBuilder.Build(field, 1, 0, 1);
        Assert.True(a.Faces.Count < 1000); Assert.InRange(a.MaximumError, 0, 1);
        for (int y = 0; y <= 128; y++) Assert.Equal(a.HeightAt(128, y), b.HeightAt(128, y), 7);
        Assert.Equal(30, world.GetCell(0, 0)!.Value.Height);
    }
    [Fact]
    public void HillRefinesAndKeepsItsPeakInsteadOfPaintingRandomTriangles()
    {
        var world = HillWorld(); var field = new TerrainHeightField(world);
        var flat = TerrainMeshBuilder.Build(field, 0, 0, .7); var hill = TerrainMeshBuilder.Build(field, 3, 3, .7);
        Assert.True(hill.Faces.Count > flat.Faces.Count);
        Assert.InRange(hill.MaximumHeight, 89, 91); Assert.InRange(hill.MaximumError, 0, 1.5);
        Assert.InRange(hill.HeightAt(448, 448), 89, 91);
        Assert.True(hill.HeightAt(448, 448) - hill.HeightAt(384, 384) > 20);
    }
    [Fact]
    public void WaterHasHorizontalLevelSeparateFromDepthAndDoesNotRewriteSnapshot()
    {
        var world = TestWorld.Create();
        for (int x = 100; x <= 180; x++) for (int y = 100; y <= 180; y++) TestWorld.SetCell(world, x, y, new(-3 - (x - 100) * .05f, TerrainType.Water));
        var before = world.GetCell(140, 140)!.Value; var field = new TerrainHeightField(world);
        Assert.Equal(field.WaterLevel(110, 110), field.WaterLevel(170, 170));
        Assert.InRange(field.WaterLevel(140, 140), 9, 10);
        Assert.True(field.GroundHeight(140, 140) < field.WaterLevel(140, 140));
        Assert.Equal(before, world.GetCell(140, 140)!.Value);
    }
    [Fact]
    public void MeshSceneRendersHillDrapesRoadsAndPicksActualSurfaceWithoutOpeningWindows()
    {
        OnSta(() =>
        {
            var world = HillWorld();
            for (int x = 63; x <= 106; x++) world.Roads.Add(new(new(x, 87), RoadType.Ordinary, RoadDirection.TwoWay)); world.RebuildRoadNetwork();
            var builder = new CityBuildingService(); var home = builder.Place(world, new(85, 88), BuildingKind.Home);
            builder.Place(world, new(97, 88), BuildingKind.Workplace); builder.Place(world, new(76, 86), BuildingKind.School);
            new PopulationService().SettleFamily(world, home.Id);
            int index = 0; foreach (var person in world.City.Residents) { person.Activity = ResidentActivity.Walking; person.Position = new(85 + index++ * .6, 87.5); }
            world.City.Vehicles.Add(new Vehicle { Id = Guid.NewGuid(), Kind = VehicleKind.Bus, Position = new(92.5, 87.5), HeadingX = 1 });
            var viewport = new Canvas { Width = 1100, Height = 760, Background = new SolidColorBrush(Color.FromRgb(64, 85, 89)) }; var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(1100, 760)); viewport.Arrange(new Rect(0, 0, 1100, 760));
            using var renderer = new WorldMapRenderer(viewport, content);
            var errors = new List<string>(); renderer.FeedbackRequested += (_, _, reason) => errors.Add(reason);
            var watch = Stopwatch.StartNew(); Complete(renderer.SetWorldAsync(world));
            renderer.FocusPosition(new(88, 88), 11); Complete(renderer.WaitForTerrainAsync()); renderer.RefreshCity(null, null); viewport.UpdateLayout();
            Assert.Empty(errors); Assert.NotNull(renderer.MeshScene); Assert.True(renderer.MeshScene.TerrainTriangles > 0);
            foreach (var cell in new[] { new RoadCell(88, 88), new RoadCell(94, 94), new RoadCell(100, 95) })
            {
                var point = new Point((cell.X + .5) * 2.5, (cell.Y + .5) * 2.5); var screen = renderer.GroundToView(point);
                Assert.Equal(cell, renderer.PickConstructionCell(screen));
                Assert.InRange((renderer.ViewToGround(screen) - point).Length, 0, .0001);
            }
            var scene = renderer.MeshScene;
            var anchorGround = new Point(94.5 * 2.5, 94.5 * 2.5); var anchorScreen = renderer.GroundToView(anchorGround);
            scene.ZoomAt(anchorScreen, 1.15); Complete(renderer.WaitForTerrainAsync());
            Assert.InRange((renderer.GroundToView(anchorGround) - anchorScreen).Length, 0, .0001);
            scene.Pan(new Vector(30, 20)); Complete(renderer.WaitForTerrainAsync());
            Assert.InRange((renderer.GroundToView(anchorGround) - anchorScreen - new Vector(30, 20)).Length, 0, .0001);
            Assert.Equal(new RoadCell(94, 94), renderer.PickConstructionCell(renderer.GroundToView(anchorGround)));
            var road = (ModelVisual3D)scene.View.Children[1]; int checkedVertices = 0;
            foreach (var geometry in Geometries(road.Content)) foreach (var point in ((MeshGeometry3D)geometry.Geometry).Positions)
                {
                    double difference = point.Y - scene.SurfaceHeight(point.X, point.Z);
                    Assert.InRange(difference, .0019, .0041); checkedVertices++;
                }
            Assert.True(checkedVertices > 100);
            var image = new RenderTargetBitmap(1100, 760, 96, 96, PixelFormats.Pbgra32); image.Render(viewport);
            Save(image, "terrain-hill-experiment.png");
            var pixels = new byte[1100 * 760 * 4]; image.CopyPixels(pixels, 1100 * 4, 0);
            Assert.True(pixels.Where((_, i) => i % 4 == 1).Distinct().Count() > 25, "Viewport3D rendered a blank image.");
            foreach (var cell in new[] { new RoadCell(90, 90), new RoadCell(91, 90), new RoadCell(90, 91) })
            {
                var p = renderer.GroundToView(new((cell.X + .5) * 2.5, (cell.Y + .5) * 2.5));
                Assert.InRange(p.X, 0, 1099); Assert.InRange(p.Y, 0, 759);
                int at = ((int)p.Y * 1100 + (int)p.X) * 4;
                Assert.True(pixels[at] < pixels[at + 2] && pixels[at + 2] < pixels[at + 1], "Terrain palette UV mapping changed olive land into unrelated colours.");
            }
            output.WriteLine($"Scene: {scene.TerrainTriangles} visible ground/water triangles, terrain build {scene.LastBuildMilliseconds:F0} ms, total {watch.Elapsed.TotalSeconds:F2} s, source approximation max {scene.MaximumVisibleError:F2} m.");
            var frameWatch = Stopwatch.StartNew(); long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) renderer.RefreshCity(null, null);
            frameWatch.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            output.WriteLine($"Scene update: {frameWatch.Elapsed.TotalMilliseconds / 200:F3} ms/frame, {allocated / 200} bytes/frame.");
            Assert.True(allocated / 200 < 100_000, "Static meshes are being rebuilt during regular simulation frames.");
            Complete(renderer.SetTerrainMeshModeAsync(false)); Assert.Null(renderer.MeshScene); Assert.Equal(Visibility.Visible, content.Visibility);
        });
    }
    [Fact]
    public void GeneratedDefaultWorldUsesVisibleGeometryBudgetAndCanFocusAHill()
    {
        OnSta(() =>
        {
            var world = new WorldGenerator().Generate(12345);
            var viewport = new Canvas { Width = 1280, Height = 800, Background = new SolidColorBrush(Color.FromRgb(64, 85, 89)) }; var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(1280, 800)); viewport.Arrange(new Rect(0, 0, 1280, 800));
            using var renderer = new WorldMapRenderer(viewport, content); var errors = new List<string>(); renderer.FeedbackRequested += (_, _, reason) => errors.Add(reason);
            var watch = Stopwatch.StartNew(); Complete(renderer.SetWorldAsync(world)); double initial = watch.Elapsed.TotalSeconds;
            Assert.NotEmpty(world.WaterBodies);
            double worstBank = 0; int shoreSamples = 0;
            for (int x = 4; x < world.TotalCellWidth - 4; x += 4) for (int y = 4; y < world.TotalCellHeight - 4; y += 4)
                {
                    if (world.GetCell(x, y) is not { Terrain: TerrainType.Water } wet) continue;
                    double level = renderer.MeshScene!.Field.WaterLevel(x, y); Assert.True(wet.Height <= level - .5);
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        if (world.GetCell(x + dx, y + dy) is { Terrain: not TerrainType.Water } bank)
                        { worstBank = Math.Max(worstBank, bank.Height - level); shoreSamples++; }
                }
            Assert.True(shoreSamples > 100); Assert.InRange(worstBank, 0, 2);
            output.WriteLine($"Generated shoreline: {shoreSamples} sampled banks; maximum immediate dry-bank height above water {worstBank:F1} m.");
            renderer.FocusPosition(new(world.TotalCellWidth / 10.0, world.TotalCellHeight / 10.0), .3);
            Assert.Equal(0, renderer.MeshScene!.TerrainPatchBuildCount);
            var cameraWatch = Stopwatch.StartNew();
            for (int i = 0; i < 60; i++) renderer.MeshScene.Pan(new Vector(i % 2 == 0 ? 2 : -2, 0));
            cameraWatch.Stop();
            Assert.Equal(0, renderer.MeshScene.TerrainPatchBuildCount);
            var overviewImage = new RenderTargetBitmap(1280, 800, 96, 96, PixelFormats.Pbgra32); overviewImage.Render(viewport); Save(overviewImage, "generated-world-overview.png");
            output.WriteLine($"Overview camera CPU update: {cameraWatch.Elapsed.TotalMilliseconds / 60:F2} ms/move, no mesh builds (not GPU frame time).");
            Assert.True(renderer.FocusHill()); Complete(renderer.WaitForTerrainAsync()); viewport.UpdateLayout();
            Assert.Empty(errors); var scene = renderer.MeshScene!;
            Assert.InRange(scene.TerrainTriangles, 100, 250_000);
            Assert.InRange(scene.MaximumVisibleError, 0, 2);
            var image = new RenderTargetBitmap(1280, 800, 96, 96, PixelFormats.Pbgra32); image.Render(viewport); Save(image, "generated-world-hill.png");
            output.WriteLine($"5x5 world: initial scene {initial:F2} s; overview {scene.OverviewTriangles} triangles; hill {scene.TerrainTriangles} visible triangles; hill rebuild {scene.LastBuildMilliseconds:F0} ms; approximation max {scene.MaximumVisibleError:F2} m.");
            var log = Environment.GetEnvironmentVariable("CITY_MESH_PERFORMANCE_LOG");
            if (!string.IsNullOrEmpty(log)) File.AppendAllText(log, $"5x5: initial scene {initial:F2} s; hill {scene.TerrainTriangles} triangles; rebuild {scene.LastBuildMilliseconds:F0} ms; max error {scene.MaximumVisibleError:F2} m.\n");
            var lake = world.WaterBodies.OrderBy(b => Math.Abs(b.SeedX - world.TotalCellWidth / 2) + Math.Abs(b.SeedY - world.TotalCellHeight / 2)).First();
            renderer.FocusPosition(new(lake.SeedX / 5.0, lake.SeedY / 5.0), 8); Complete(renderer.WaitForTerrainAsync());
            var lakeImage = new RenderTargetBitmap(1280, 800, 96, 96, PixelFormats.Pbgra32); lakeImage.Render(viewport); Save(lakeImage, "generated-lake-shore.png");
        });
    }
    [Fact]
    public void CameraReturnReusesFrozenMeshesAndDecorationsAndCacheCanEvictOldAreas()
    {
        OnSta(() =>
        {
            var world = HillWorld();
            var viewport = new Canvas { Width = 640, Height = 480 }; var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(640, 480)); viewport.Arrange(new Rect(0, 0, 640, 480));
            using var renderer = new WorldMapRenderer(viewport, content);
            Complete(renderer.SetWorldAsync(world)); var scene = renderer.MeshScene!;
            renderer.FocusPosition(new(40, 40), 12); Complete(renderer.WaitForTerrainAsync());
            var firstModels = Geometries(((ModelVisual3D)scene.View.Children[0]).Content).ToHashSet();
            Assert.All(firstModels, model => Assert.True(model.IsFrozen));
            int initialBuilds = scene.TerrainPatchBuildCount;
            renderer.FocusPosition(new(160, 160), 12);
            // A camera jump has a pickable coarse surface immediately, before detailed work completes.
            Assert.NotNull(scene.PickGround(new(320, 240)));
            Assert.True(scene.PendingVisiblePatchCount > 0);
            Complete(renderer.WaitForTerrainAsync());
            int awayBuilds = scene.TerrainPatchBuildCount;
            Assert.True(awayBuilds > initialBuilds);
            int roadBuilds = scene.RoadPatchBuildCount, treeBuilds = scene.NaturePatchBuildCount;
            var returnWatch = Stopwatch.StartNew();
            renderer.FocusPosition(new(40, 40), 12); Complete(renderer.WaitForTerrainAsync());
            returnWatch.Stop();
            var returnedModels = Geometries(((ModelVisual3D)scene.View.Children[0]).Content).ToHashSet();
            Assert.True(firstModels.SetEquals(returnedModels), "Returning to a cached area replaced its frozen rendering geometry.");
            Assert.Equal(awayBuilds, scene.TerrainPatchBuildCount);
            Assert.Equal(roadBuilds, scene.RoadPatchBuildCount); Assert.Equal(treeBuilds, scene.NaturePatchBuildCount);
            Assert.Equal(0, scene.PendingVisiblePatchCount);
            output.WriteLine($"Cached camera return: {returnWatch.Elapsed.TotalMilliseconds:F2} ms CPU, {returnedModels.Count} reused models; {scene.CachedPatchCount} cached patches, {scene.CachedTerrainBytes / 1048576.0:F1} MiB estimated; zero terrain/road/tree rebuilds.");
            // The configurable memory budget evicts inactive areas, while the active/preload working set stays resident.
            scene.TerrainCacheBudgetBytes = 1; scene.Pan(new Vector(0, 0));
            Assert.True(scene.TerrainCacheHits > 0);
            int beforeReload = scene.TerrainPatchBuildCount;
            renderer.FocusPosition(new(160, 160), 12); Complete(renderer.WaitForTerrainAsync());
            Assert.True(scene.TerrainPatchBuildCount > beforeReload);
            renderer.FocusPosition(new(40, 40), .5); Complete(renderer.WaitForTerrainAsync());
            Assert.Equal(0, scene.CachedPatchCount); Assert.Equal(0, scene.CachedTerrainBytes);
            Assert.Equal(scene.OverviewTriangles, scene.TerrainTriangles);
            Assert.InRange(scene.OverviewTriangles, 100, 4096);
            Assert.True(double.IsNaN(scene.MaximumVisibleError));
        });
    }
    [Fact]
    public void RapidCameraRequestsFinishNewestViewAndRoadEditsInvalidateCachedDecorations()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            var viewport = new Canvas { Width = 640, Height = 480 }; var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(640, 480)); viewport.Arrange(new Rect(0, 0, 640, 480));
            using var renderer = new WorldMapRenderer(viewport, content); Complete(renderer.SetWorldAsync(world));
            var scene = renderer.MeshScene!;
            renderer.FocusPosition(new(30, 30), 12);
            renderer.FocusPosition(new(160, 160), 12);
            renderer.FocusPosition(new(90, 90), 12);
            Complete(renderer.WaitForTerrainAsync());
            Assert.Equal(0, scene.PendingVisiblePatchCount);
            var point = renderer.GroundToView(new(90.5 * 2.5, 90.5 * 2.5));
            Assert.Equal(new RoadCell(90, 90), renderer.PickConstructionCell(point));
            int built = scene.TerrainPatchBuildCount, roadBuilt = scene.RoadPatchBuildCount;
            world.Roads.Add(new(new(90, 90), RoadType.Ordinary, RoadDirection.TwoWay)); world.RebuildRoadNetwork(); scene.RefreshRoads();
            Assert.Equal(built, scene.TerrainPatchBuildCount); Assert.True(scene.RoadPatchBuildCount > roadBuilt);
            Assert.NotEmpty(Geometries(((ModelVisual3D)scene.View.Children[1]).Content));
            // A terrain view can be disposed with work in flight without modifying its replacement flat renderer.
            renderer.FocusPosition(new(160, 160), 9); Complete(renderer.SetTerrainMeshModeAsync(false));
            Complete(scene.WhenIdle); Assert.Null(renderer.MeshScene); Assert.Equal(Visibility.Visible, content.Visibility);
        });
    }
    [Fact]
    public void LegacyLakeGradesHighBanksAndIslandWithoutChangingSavedTerrain()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            for (int x = 0; x < world.TotalCellWidth; x++) for (int y = 0; y < world.TotalCellHeight; y++)
                {
                    bool wet = x is > 240 and < 440 && y is > 240 and < 440 && !(x is > 320 and < 350 && y is > 320 and < 350);
                    TestWorld.SetCell(world, x, y, wet ? new(-8, TerrainType.Water) : new(20 + x * .2f, TerrainType.Forest, 6, true));
                }
            var snapshot = world.GetCell(440, 340)!.Value; var field = new TerrainHeightField(world);
            double level = field.WaterLevel(400, 340);
            foreach (var p in new[] { (X: 440, Y: 340), (X: 349, Y: 335), (X: 335, Y: 349) })
            {
                Assert.InRange(field.SourceHeight(p.X, p.Y) - level, 0, 1.5);
                Assert.InRange(field.GroundHeight(p.X, p.Y) - level, 0, 1.5);
            }
            Assert.Equal(snapshot, world.GetCell(440, 340)!.Value);
            Assert.True(snapshot.Height - level > 20);
            Assert.Equal(level, field.WaterLevel(250, 250));
            var viewport = new Canvas { Width = 1100, Height = 760 }; var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(1100, 760)); viewport.Arrange(new Rect(0, 0, 1100, 760));
            using var renderer = new WorldMapRenderer(viewport, content); Complete(renderer.SetWorldAsync(world));
            renderer.FocusPosition(new(68, 68), 6); Complete(renderer.WaitForTerrainAsync());
            var image = new RenderTargetBitmap(1100, 760, 96, 96, PixelFormats.Pbgra32); image.Render(viewport); Save(image, "legacy-lake-shore.png");
        });
    }
    [Fact]
    public void HousingAppearanceAndTransparencyInvalidateInstanceCacheWithoutRebuildingTerrain()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            for (int x = 75; x <= 100; x++) world.Roads.Add(new(new(x, 87), RoadType.Ordinary, RoadDirection.TwoWay));
            world.RebuildRoadNetwork();
            var home = new CityBuildingService().PlaceHome(world, new(88, 88), HousingType.HighRise, 6);
            var viewport = new Canvas { Width = 640, Height = 480 }; var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(640, 480)); viewport.Arrange(new Rect(0, 0, 640, 480));
            using var renderer = new WorldMapRenderer(viewport, content); Complete(renderer.SetWorldAsync(world));
            renderer.FocusPosition(new(88.5, 88.5), 12); Complete(renderer.WaitForTerrainAsync());
            var scene = renderer.MeshScene!; var buildings = (ModelVisual3D)scene.View.Children[2];
            var first = buildings.Content; int terrainBuilds = scene.TerrainPatchBuildCount;
            renderer.RefreshCity(null, null); Assert.Same(first, buildings.Content);
            double originalHeight = first.Bounds.SizeY;
            home.Housing!.Floors = 9; world.City.Revision++; renderer.RefreshCity(null, null);
            Assert.True(buildings.Content.Bounds.SizeY > originalHeight + .8);
            Assert.NotSame(first, buildings.Content);
            Assert.All(Geometries(buildings.Content), geometry => Assert.Equal(1, ((DiffuseMaterial)geometry.Material).Brush.Opacity));
            scene.SetBuildingsTransparent(true);
            Assert.All(Geometries(buildings.Content), geometry => Assert.Equal(.18, ((DiffuseMaterial)geometry.Material).Brush.Opacity));
            scene.SetBuildingsTransparent(false);
            Assert.All(Geometries(buildings.Content), geometry => Assert.Equal(1, ((DiffuseMaterial)geometry.Material).Brush.Opacity));
            var beforeWear = ((SolidColorBrush)((DiffuseMaterial)Geometries(buildings.Content).First().Material).Brush).Color;
            home.Housing.Wear = 85; world.City.Revision++; renderer.RefreshCity(null, null);
            var afterWear = ((SolidColorBrush)((DiffuseMaterial)Geometries(buildings.Content).First().Material).Brush).Color;
            Assert.True(afterWear.R < beforeWear.R); Assert.Equal(terrainBuilds, scene.TerrainPatchBuildCount);
            var roof = scene.Project(new Point3D(88.5, scene.SurfaceHeight(88.5, 88.5) + 2.75, 88.5));
            Assert.Equal(home.Cell, scene.PickBuilding(roof));
            scene.SetBuildingsTransparent(true); Assert.Contains(home.Cell, scene.PickBuildings(roof));
            world.Roads.Add(new(new(77, 76), RoadType.Ordinary, RoadDirection.TwoWay)); world.RebuildRoadNetwork();
            var edgeHome = new CityBuildingService().PlaceHome(world, new(77, 77), HousingType.HighRise, 9);
            renderer.FocusPosition(new(77.5, 77.5), 24); Complete(renderer.WaitForTerrainAsync());
            scene.Pan(new Vector(0, 370)); Complete(renderer.WaitForTerrainAsync());
            var ground = scene.Project(new Point3D(77.5, scene.SurfaceHeight(77.5, 77.5), 77.5));
            var edgeRoof = scene.Project(new Point3D(77.5, scene.SurfaceHeight(77.5, 77.5) + 2.75, 77.5));
            Assert.True(ground.Y > 560); Assert.InRange(edgeRoof.Y, 0, 480);
            Assert.Equal(edgeHome.Cell, scene.PickBuilding(edgeRoof));
        });
    }
    [Fact]
    public void WoodworkingUsesItsOwnAppearanceInBothMapModes()
    {
        OnSta(() =>
        {
            var world = TestWorld.Create();
            for (int x = 85; x <= 96; x++) world.Roads.Add(new(new(x, 87), RoadType.Ordinary, RoadDirection.TwoWay));
            world.RebuildRoadNetwork();
            var workplace = new CityBuildingService().Place(world, new(88, 88), BuildingKind.Workplace);
            var complex = WoodworkingSystem.Place(world, new(92, 88));
            var viewport = new Canvas { Width = 900, Height = 650 }; var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(900, 650)); viewport.Arrange(new Rect(0, 0, 900, 650));
            using var renderer = new WorldMapRenderer(viewport, content);
            Complete(renderer.SetWorldAsync(world));
            renderer.FocusPosition(new(92.1, 88.5), 14);
            Complete(renderer.WaitForTerrainAsync());

            var scene = renderer.MeshScene!;
            var visual = (ModelVisual3D)scene.View.Children[2];
            var buildings = (Model3DGroup)visual.Content;
            Assert.Collection(buildings.Children,
                ordinary => Assert.Equal(.70, ordinary.Bounds.SizeX, 6),
                woodworking => Assert.Equal(.92, woodworking.Bounds.SizeX, 6));
            var bounds = buildings.Children[1].Bounds;
            var roof = scene.Project(new Point3D(bounds.X + .365, bounds.Y + bounds.SizeY - .02, bounds.Z + .25));
            Assert.Equal(complex.Cell, scene.PickBuilding(roof));
            scene.SetBuildingsTransparent(true);
            Assert.All(Geometries(visual.Content), geometry => Assert.Equal(.18, ((DiffuseMaterial)geometry.Material).Brush.Opacity));
            scene.SetBuildingsTransparent(false);
            var image = new RenderTargetBitmap(900, 650, 96, 96, PixelFormats.Pbgra32);
            image.Render(viewport);
            Save(image, "woodworking-in-game.png");

            const double cellPixels = 10;
            var flat = new CityMapLayer(world, cellPixels);
            flat.Refresh(null, null);
            var ordinarySprite = (DrawingVisual)VisualTreeHelper.GetChild(flat, 3);
            var complexSprite = (DrawingVisual)VisualTreeHelper.GetChild(flat, 4);
            int variant = (workplace.Cell.X * 17 + workplace.Cell.Y * 31) & 3;
            Assert.Equal(StylizedArt.Building(BuildingKind.Workplace, variant, cellPixels).Bounds, ordinarySprite.ContentBounds);
            Assert.NotEqual(ordinarySprite.ContentBounds, complexSprite.ContentBounds);
            Assert.Equal(complex.Cell, flat.PickBuilding(new((complex.Cell.X + .5) * cellPixels, (complex.Cell.Y + .5) * cellPixels)));
        });
    }

    private static World HillWorld()
    {
        var world = TestWorld.Create();
        foreach (var chunk in world.Tiles[0, 0].Chunks) for (int x = 0; x < 64; x++) for (int y = 0; y < 64; y++)
                {
                    double px = chunk.X * 64 + x, py = chunk.Y * 64 + y;
                    double radius = Math.Pow((px - 448) / 110, 2) + Math.Pow((py - 448) / 130, 2);
                    double h = 25 + 65 * Math.Exp(-radius * 1.6);
                    bool water = px > 600 + Math.Sin(py / 100) * 25;
                    chunk.Cells[x, y] = water ? new(-8, TerrainType.Water) : new((float)h, py > 570 ? TerrainType.Forest : TerrainType.Plains, 5, true);
                }
        return world;
    }
    private static IEnumerable<GeometryModel3D> Geometries(Model3D model)
    {
        if (model is GeometryModel3D geometry) yield return geometry;
        else if (model is Model3DGroup group) foreach (var item in group.Children) foreach (var child in Geometries(item)) yield return child;
    }
    private static void Complete(Task task)
    {
        if (task.IsCompleted) { task.GetAwaiter().GetResult(); return; }
        var frame = new DispatcherFrame(); var dispatcher = Dispatcher.CurrentDispatcher; var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(55) };
        timer.Tick += (_, _) => frame.Continue = false; timer.Start(); task.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)));
        Dispatcher.PushFrame(frame); timer.Stop(); Assert.True(task.IsCompleted, "Mesh scene operation timed out."); task.GetAwaiter().GetResult();
    }
    private static void Save(BitmapSource image, string name)
    {
        var directory = Environment.GetEnvironmentVariable("CITY_PREVIEW_DIR"); if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(Path.Combine(directory, name)); encoder.Save(file);
    }
    private static void OnSta(Action action)
    {
        Exception? failure = null; var thread = new Thread(() => { try { action(); } catch (Exception ex) { failure = ex; } finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); Assert.True(thread.Join(TimeSpan.FromSeconds(110)), "Offscreen mesh test timed out.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
