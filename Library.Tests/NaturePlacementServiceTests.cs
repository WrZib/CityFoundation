
using Library.Models;
using Library.Population;
using Xunit;

namespace Library.Tests;

public class NaturePlacementServiceTests
{
    [Fact]
    public void PlacePark_AddsParkToWorld()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        var park = service.PlacePark(1, 1, 3, 3);

        Assert.Single(world.Parks);
        Assert.Equal(1, park.X);
        Assert.Equal(1, park.Y);
        Assert.Equal(3, park.Width);
        Assert.Equal(3, park.Height);
        Assert.Equal("Парк", park.Name);
    }

    [Fact]
    public void PlaceGreenery_AddsGreeneryToWorld()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        var greenery = service.PlaceGreenery(1, 1, 2, 2);

        Assert.Single(world.GreeneryAreas);
        Assert.Equal(1, greenery.X);
        Assert.Equal(1, greenery.Y);
        Assert.Equal("Озеленение", greenery.Name);
    }

    [Fact]
    public void PlaceBicyclePath_AddsHorizontalPath()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        var path = service.PlaceBicyclePath(1, 1, 5, 2, true);

        Assert.Single(world.BicyclePaths);
        Assert.Equal(5, path.Width);
        Assert.Equal(2, path.Height);
        Assert.Equal(5, path.LengthCells);
        Assert.Equal(2, path.WidthCells);
        Assert.True(path.IsHorizontal);
    }

    [Fact]
    public void PlaceBicyclePath_AddsVerticalPath()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        var path = service.PlaceBicyclePath(1, 1, 5, 2, false);

        Assert.Single(world.BicyclePaths);
        Assert.Equal(2, path.Width);
        Assert.Equal(5, path.Height);
        Assert.False(path.IsHorizontal);
    }

    [Fact]
    public void PlacePond_AddsPondAndCalculatesArea()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        var pond = service.PlacePond(1, 1, 3, 2, 2.5);

        Assert.Single(world.Ponds);
        Assert.Equal(2.5, pond.DepthMeters);
        Assert.True(pond.AreaSquareMeters > 0);
        Assert.Equal(3, pond.Width);
        Assert.Equal(2, pond.Height);
        Assert.Equal("Пруд", pond.Name);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    [InlineData(-1, 2)]
    [InlineData(2, -1)]
    public void PlacePark_RejectsInvalidDimensions(int width, int height)
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        Assert.Throws<ArgumentException>(() =>
            service.PlacePark(1, 1, width, height));

        Assert.Empty(world.Parks);
    }

    [Fact]
    public void PlacePark_RejectsObjectOutsideMap()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        int columns = world.TotalCellWidth / ConstructionGrid.CellSize;

        Assert.Throws<InvalidOperationException>(() =>
            service.PlacePark(columns - 1, 1, 3, 2));

        Assert.Empty(world.Parks);
    }

    [Fact]
    public void PlacePark_RejectsWaterTerrain()
    {
        var world = TestWorld.Create();
        TestWorld.SetConstructionCell(world, 1, 1, false);

        var service = new NaturePlacementService(world);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlacePark(1, 1, 1, 1));

        Assert.Empty(world.Parks);
    }

    [Fact]
    public void PlacePark_RejectsRoad()
    {
        var world = TestWorld.Create();

        var cell = new RoadCell(1, 1);
        world.Roads.Add(new Road(
            cell,
            RoadType.Ordinary,
            RoadDirection.TwoWay));

        world.RebuildRoadNetwork();

        var service = new NaturePlacementService(world);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlacePark(1, 1, 1, 1));

        Assert.Empty(world.Parks);
    }

    [Fact]
    public void PlacePark_RejectsBuilding()
    {
        var world = TestWorld.Create();

        world.City.Buildings.Add(new CityBuilding
        {
            Cell = new RoadCell(1, 1)
        });

        var service = new NaturePlacementService(world);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlacePark(1, 1, 1, 1));

        Assert.Empty(world.Parks);
    }

    [Fact]
    public void PlaceGreenery_RejectsOverlapWithPark()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        service.PlacePark(1, 1, 3, 3);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceGreenery(2, 2, 2, 2));

        Assert.Empty(world.GreeneryAreas);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void PlacePond_RejectsNonPositiveDepth(double depth)
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        Assert.Throws<ArgumentException>(() =>
            service.PlacePond(1, 1, 2, 2, depth));

        Assert.Empty(world.Ponds);
    }

    [Fact]
    public void PlaceTree_AddsTreeToWorld()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        var tree = service.PlaceTree(1, 1, TreeModelType.Spruce);

        Assert.Single(world.PlacedTrees);
        Assert.Equal(1, tree.X);
        Assert.Equal(1, tree.Y);
        Assert.Equal(TreeModelType.Spruce, tree.Type);
        Assert.Equal("Дерево", tree.Name);
    }

    [Fact]
    public void PlaceTree_RejectsNegativeCoordinates()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceTree(-1, 1, TreeModelType.Spruce));

        Assert.Empty(world.PlacedTrees);
    }

    [Fact]
    public void PlaceTree_RejectsCoordinatesOutsideMap()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        int columns = world.TotalCellWidth / ConstructionGrid.CellSize;

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceTree(columns, 1, TreeModelType.Spruce));

        Assert.Empty(world.PlacedTrees);
    }

    [Fact]
    public void PlaceTree_RejectsWaterTerrain()
    {
        var world = TestWorld.Create();
        TestWorld.SetConstructionCell(world, 1, 1, false);

        var service = new NaturePlacementService(world);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceTree(1, 1, TreeModelType.Spruce));

        Assert.Empty(world.PlacedTrees);
    }

    [Fact]
    public void PlaceTree_RejectsRoad()
    {
        var world = TestWorld.Create();

        var cell = new RoadCell(1, 1);
        world.Roads.Add(new Road(
            cell,
            RoadType.Ordinary,
            RoadDirection.TwoWay));

        world.RebuildRoadNetwork();

        var service = new NaturePlacementService(world);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceTree(1, 1, TreeModelType.Spruce));

        Assert.Empty(world.PlacedTrees);
    }

    [Fact]
    public void PlaceTree_RejectsBuilding()
    {
        var world = TestWorld.Create();

        world.City.Buildings.Add(new CityBuilding
        {
            Cell = new RoadCell(1, 1)
        });

        var service = new NaturePlacementService(world);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceTree(1, 1, TreeModelType.Spruce));

        Assert.Empty(world.PlacedTrees);
    }

    [Fact]
    public void PlaceTree_RejectsBicyclePath()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        service.PlaceBicyclePath(1, 1, 3, 2, true);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceTree(2, 1, TreeModelType.Spruce));

        Assert.Empty(world.PlacedTrees);
    }

    [Fact]
    public void PlaceTree_RejectsPond()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        service.PlacePond(1, 1, 3, 3, 2);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceTree(2, 2, TreeModelType.Spruce));

        Assert.Empty(world.PlacedTrees);
    }

    [Fact]
    public void PlaceTree_RejectsDuplicateTree()
    {
        var world = TestWorld.Create();
        var service = new NaturePlacementService(world);

        service.PlaceTree(1, 1, TreeModelType.Spruce);

        Assert.Throws<InvalidOperationException>(() =>
            service.PlaceTree(1, 1, TreeModelType.Poplar));

        Assert.Single(world.PlacedTrees);
    }
}
