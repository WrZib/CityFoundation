using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows;
using Library.Incidents;
using Library.Models;

namespace CityFoundation.Rendering;

public sealed partial class TerrainMeshScene
{
    private int bareGroundCount;
    private long bareGroundRevision = -1;
    private long bareGroundRoadRevision;
    private long drawnTreeFallRevision;
    private Dictionary<(int X, int Y), Patch>? bareGroundPatches;
    private static readonly Lazy<Model3DGroup[]> TreeModels = new(() =>
    [
        MakeTree(.25, .65, Color.FromRgb(55, 115, 75), 8),
        MakeTree(.32, .45, Color.FromRgb(75, 145, 75), 12),
        MakeTree(.14, .85, Color.FromRgb(65, 125, 80), 8)
    ]);
    private readonly List<(Guid Id, Rect3D Bounds)> fallenTreeBounds = new();
    private readonly List<(TornadoTree Tree, Rect3D Bounds)> tornadoTreeBounds = new();

    private void RefreshIncidentGround()
    {
        var cells = world.City.Incidents.BareGround;
        if (cells.Count == 0)
        {
            incidentGround.Content = null;
            bareGroundCount = 0;
            return;
        }
        if (cells.Count == bareGroundCount && bareGroundRevision == world.City.Incidents.GroundRevision &&
            bareGroundRoadRevision == world.RoadNetwork.Revision &&
            ReferenceEquals(bareGroundPatches, visibleLookup)) return;
        bareGroundCount = cells.Count;
        bareGroundRevision = world.City.Incidents.GroundRevision;
        bareGroundRoadRevision = world.RoadNetwork.Revision;
        bareGroundPatches = visibleLookup;
        var ground = new MeshPrimitives();
        foreach (var cell in cells)
        {
            if (!visibleLookup.ContainsKey((cell.X * ConstructionGrid.CellSize / 128, cell.Y * ConstructionGrid.CellSize / 128))) continue;
            if (world.RoadNetwork.Roads.ContainsKey(cell) || CoveredBy(world.BicyclePaths, cell) || CoveredBy(world.Ponds, cell)) continue;
            var color = Color.FromRgb(158, 118, 80);
            var center = PointAt(cell.X + .5, cell.Y + .5);
            var a = PointAt(cell.X, cell.Y);
            var b = PointAt(cell.X + 1, cell.Y);
            var c = PointAt(cell.X + 1, cell.Y + 1);
            var d = PointAt(cell.X, cell.Y + 1);
            ground.Triangle(a, b, center, color);
            ground.Triangle(b, c, center, color);
            ground.Triangle(c, d, center, color);
            ground.Triangle(d, a, center, color);
        }
        incidentGround.Content = ground.Finish(true);

        Point3D PointAt(double x, double y) => new(x, SurfaceHeight(x, y) + .037, y);
    }

    private static bool CoveredBy(IEnumerable<NatureObject> objects, RoadCell cell) =>
        objects.Any(item => cell.X >= item.X && cell.Y >= item.Y && cell.X < item.X + item.Width && cell.Y < item.Y + item.Height);

    private static Model3DGroup MakeTree(double radius, double height, Color foliage, int sides)
    {
        var mesh = new MeshPrimitives();
        var bark = Color.FromRgb(116, 85, 55);
        mesh.Box(-.035, -.035, .035, .035, 0, .35, bark, bark);
        mesh.Cone(0, 0, .35, radius, height, foliage, sides);
        return mesh.Finish();
    }

    private static Model3DGroup TreeModel(TreeModelType? type) => TreeModels.Value[(int)(type switch
    {
        TreeModelType.Deciduous => TreeModelType.Deciduous,
        TreeModelType.Poplar => TreeModelType.Poplar,
        _ => TreeModelType.Spruce
    })];

    private static Model3DGroup PlaceTree(Model3DGroup mesh, Point3D root, Vector3D? fallDirection = null)
    {
        var transform = Matrix3D.Identity;
        if (fallDirection is { } direction)
            transform.Rotate(new Quaternion(Vector3D.CrossProduct(new(0, 1, 0), direction), 90));
        transform.Translate(new(root.X, root.Y, root.Z));
        var tree = new Model3DGroup { Transform = new MatrixTransform3D(transform) };
        tree.Children.Add(mesh);
        tree.Freeze();
        return tree;
    }

    private void AddFallenTrees(Model3DGroup group)
    {
        fallenTreeBounds.Clear();
        foreach (var tree in world.City.Incidents.FallenTrees)
        {
            double roadX = tree.Road.X + .5, roadZ = tree.Road.Y + .5;
            var direction = new Vector3D(tree.Road.X - tree.Source.X, 0, tree.Road.Y - tree.Source.Y);
            double x = roadX - direction.X * .50, z = roadZ - direction.Z * .50;
            if (!StaticInView(roadX, roadZ) && !StaticInView(x, z)) continue;
            var mesh = TreeModel(tree.Type);
            var model = LayTree(mesh, x, z, direction);
            group.Children.Add(model);
            fallenTreeBounds.Add((tree.Id, model.Bounds));
        }
    }

    private Model3DGroup LayGeneratedTree(double x, double z, double variant, int fall)
    {
        var mesh = new MeshPrimitives();
        var bark = Color.FromRgb(116, 100, 74);
        mesh.Box(-.023, -.023, .023, .023, 0, .38, bark, bark);
        mesh.Cone(0, 0, .17, .25, .65,
            variant < .3 ? Color.FromRgb(91, 128, 102) : Color.FromRgb(129, 152, 107));
        double angle = fall * Math.PI / 4;
        return LayTree(mesh.Finish(), x, z, new(Math.Cos(angle), 0, Math.Sin(angle)));
    }

    private Model3DGroup LayTree(Model3DGroup mesh, double x, double z, Vector3D direction)
    {
        double baseHeight = Math.Max(SurfaceHeight(x, z), SurfaceHeight(x + direction.X * .5, z + direction.Z * .5));
        double crownRadius = Math.Max(mesh.Bounds.SizeX, mesh.Bounds.SizeZ) / 2;
        return PlaceTree(mesh, new(x, baseHeight + crownRadius + .004, z), direction);
    }

    internal Guid? PickFallenTree(Point screen)
    {
        if (fallenTreeBounds.Count == 0) return null;
        var ray = Ray(screen);
        double nearest = PickGround(screen) is { } ground ? (ground - ray.Origin).Length + .02 : double.PositiveInfinity;
        foreach (var building in buildingBoxes)
            if (MeshPrimitives.RayBox(ray.Origin, ray.Direction, building.Box) is { } distance && distance < nearest)
                nearest = distance;
        Guid? result = null;
        foreach (var (id, bounds) in fallenTreeBounds)
            if (MeshPrimitives.RayBox(ray.Origin, ray.Direction, bounds) is { } distance && distance < nearest)
            {
                nearest = distance;
                result = id;
            }
        return result;
    }

    internal TornadoTree? PickTornadoTree(Point screen)
    {
        if (tornadoTreeBounds.Count == 0) return null;
        var ray = Ray(screen);
        double nearest = PickGround(screen) is { } ground ? (ground - ray.Origin).Length + .02 : double.PositiveInfinity;
        foreach (var building in buildingBoxes)
            if (MeshPrimitives.RayBox(ray.Origin, ray.Direction, building.Box) is { } distance && distance < nearest)
                nearest = distance;
        TornadoTree? result = null;
        foreach (var (tree, bounds) in tornadoTreeBounds)
            if (MeshPrimitives.RayBox(ray.Origin, ray.Direction, bounds) is { } distance && distance < nearest)
            {
                nearest = distance;
                result = tree;
            }
        return result;
    }

    internal bool IsVisibleTornadoGround(RoadCell cell) =>
        !world.RoadNetwork.Roads.ContainsKey(cell) && !CoveredBy(world.BicyclePaths, cell) && !CoveredBy(world.Ponds, cell);
}
