
namespace Library.Models;

using Library.Construction;

public class NaturePlacementService
{
    private readonly World world;

    public NaturePlacementService(World world)
    {
        this.world = world;
    }

    public Park PlacePark(int x, int y, int width, int height)
    {
        CheckArea(x, y, width, height);

        var park = new Park
        {
            X = x,
            Y = y,
            Width = width,
            Height = height
        };

        world.Parks.Add(park);
        return park;
    }

    public BicyclePath PlaceBicyclePath(
        int x, int y, int length, int width, bool horizontal)
    {
        int objectWidth = horizontal ? length : width;
        int objectHeight = horizontal ? width : length;

        CheckArea(x, y, objectWidth, objectHeight);

        var path = new BicyclePath
        {
            X = x,
            Y = y,
            Width = objectWidth,
            Height = objectHeight,
            LengthCells = length,
            WidthCells = width,
            IsHorizontal = horizontal
        };

        world.BicyclePaths.Add(path);
        return path;
    }

    public Greenery PlaceGreenery(
        int x, int y, int width, int height)
    {
        CheckArea(x, y, width, height);

        var greenery = new Greenery
        {
            X = x,
            Y = y,
            Width = width,
            Height = height
        };

        world.GreeneryAreas.Add(greenery);
        return greenery;
    }

    public Pond PlacePond(
        int x, int y, int width, int height, double depthMeters)
    {
        CheckArea(x, y, width, height);

        if (depthMeters <= 0)
            throw new ArgumentException("Глубина пруда должна быть больше нуля.");

        var grid = new ConstructionGrid(world);
        double cellSize = grid.ConstructionCellSizeMeters;

        var pond = new Pond
        {
            X = x,
            Y = y,
            Width = width,
            Height = height,
            DepthMeters = depthMeters,
            AreaSquareMeters = width * height * cellSize * cellSize
        };

        world.Ponds.Add(pond);
        return pond;
    }

    private void CheckArea(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentException("Размеры объекта должны быть больше нуля.");

        int columns = world.TotalCellWidth / ConstructionGrid.CellSize;
        int rows = world.TotalCellHeight / ConstructionGrid.CellSize;

        if (x < 0 || y < 0 ||
            x + width > columns ||
            y + height > rows)
        {
            throw new InvalidOperationException(
                "Объект выходит за границы карты.");
        }

        var terrainService = new RoadConstructionService(world);

        for (int currentX = x; currentX < x + width; currentX++)
        {
            for (int currentY = y; currentY < y + height; currentY++)
            {
                var cell = new RoadCell(currentX, currentY);

                if (terrainService.CheckTerrain(cell) != null)
                {
                    throw new InvalidOperationException(
                        "На выбранном участке нельзя размещать объекты природы.");
                }

                if (world.RoadNetwork.Roads.ContainsKey(cell))
                {
                    throw new InvalidOperationException(
                        "На выбранном участке уже находится дорога.");
                }

                if (world.City.Buildings.Any(b => b.Cell == cell))
                {
                    throw new InvalidOperationException(
                        "На выбранном участке уже находится здание.");
                }

                if (IsOccupiedByNature(currentX, currentY))
                {
                    throw new InvalidOperationException(
                        "На выбранном участке уже находится другой объект природы.");
                }
            }
        }
    }

    private bool IsOccupiedByNature(int x, int y)
    {
        foreach (var park in world.Parks)
            if (ContainsCell(park, x, y)) return true;

        foreach (var path in world.BicyclePaths)
            if (ContainsCell(path, x, y)) return true;

        foreach (var greenery in world.GreeneryAreas)
            if (ContainsCell(greenery, x, y)) return true;

        foreach (var pond in world.Ponds)
            if (ContainsCell(pond, x, y)) return true;

        return false;
    }

    private bool ContainsCell(NatureObject obj, int x, int y)
    {
        return x >= obj.X &&
               y >= obj.Y &&
               x < obj.X + obj.Width &&
               y < obj.Y + obj.Height;
    }

    public PlacedTree PlaceTree(int x, int y, TreeModelType type)
    {
        if (x < 0 || y < 0)
            throw new InvalidOperationException("Нельзя размещать дерево за границами карты.");

        int columns = world.TotalCellWidth / ConstructionGrid.CellSize;
        int rows = world.TotalCellHeight / ConstructionGrid.CellSize;

        if (x >= columns || y >= rows)
            throw new InvalidOperationException("Нельзя размещать дерево за границами карты.");

        var cell = new RoadCell(x, y);

        var terrainService = new RoadConstructionService(world);

        if (terrainService.CheckTerrain(cell) != null)
            throw new InvalidOperationException("На этом участке нельзя посадить дерево.");

        if (world.RoadNetwork.Roads.ContainsKey(cell))
            throw new InvalidOperationException("На дороге нельзя посадить дерево.");

        if (world.City.Buildings.Any(b => b.Cell == cell))
            throw new InvalidOperationException("На здании нельзя посадить дерево.");

        foreach (var path in world.BicyclePaths)
            if (ContainsCell(path, x, y))
                throw new InvalidOperationException("На велодорожке нельзя посадить дерево.");

        foreach (var pond in world.Ponds)
            if (ContainsCell(pond, x, y))
                throw new InvalidOperationException("В пруду нельзя посадить дерево.");

        foreach (var tree in world.PlacedTrees)
            if (tree.X == x && tree.Y == y)
                throw new InvalidOperationException("На этой клетке уже растёт дерево.");

        var placedTree = new PlacedTree
        {
            X = x,
            Y = y,
            Type = type
        };

        world.PlacedTrees.Add(placedTree);

        return placedTree;
    }
}
