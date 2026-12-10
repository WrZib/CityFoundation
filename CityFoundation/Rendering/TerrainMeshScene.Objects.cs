using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Library.Construction;
using Library.Models;
using Library.Population;
using Library.Terrain;
using Library.Transport;

namespace CityFoundation.Rendering;

public sealed partial class TerrainMeshScene
{
    private readonly Dictionary<BuildingAppearanceKey, Model3DGroup> buildingModels = new();
    private readonly Dictionary<BuildingAppearanceKey, Model3DGroup> transparentBuildingModels = new();
    public bool BuildingsTransparent { get; private set; }
    public void SetBuildingsTransparent(bool transparent)
    {
        if (BuildingsTransparent == transparent) return;
        BuildingsTransparent = transparent; cityRevision = -1; RebuildBuildings();
    }
    private readonly Dictionary<(bool Person, VehicleKind Kind, bool Blocked, bool Aircraft, bool Ship), Model3DGroup> actorModels = new();
    private readonly Dictionary<Guid, ActorNode> actors = new();
    private readonly List<(RoadCell Cell, Rect3D Box)> buildingBoxes = new();

    private readonly Dictionary<Guid, ModelVisual3D> incidentVisuals = new();
    private int incidentGeneration;

    private sealed class ActorNode
    {
        public ModelVisual3D Visual { get; } = new();
        public MatrixTransform3D Transform { get; } = new();
        public Rect3D Bounds { get; set; }
        public int Generation { get; set; }
        public double Angle { get; set; }
        public bool Initialized { get; set; }
        public bool Person { get; set; }
        public ActorNode() { Visual.Transform = Transform; }
    }
    private sealed class PatchDecoration
    {
        public (long Roads, long City, bool Grid) RoadStamp = (-1, -1, false);
        public Model3DGroup? Roads;
        public (long Roads, long City, bool Trees) NatureStamp = (-1, -1, false);
        public Model3DGroup? Nature;
        public Model3DGroup? Resources;
    }
    private readonly ConditionalWeakTable<Patch, PatchDecoration> decorations = new();
    private readonly Dictionary<Guid, (double X, double Z, double Low, double High, BuildingAppearanceKey Appearance, bool Transparent, Model3DGroup Model, Rect3D Bounds)> buildingInstances = new();
    private Patch? decorationPatch;
    private long roadCityRevision = -1;
    public int RoadPatchBuildCount { get; private set; }
    public int NaturePatchBuildCount { get; private set; }
    private bool StaticInView(double x, double y) => visibleLookup.ContainsKey(((int)(x * 5) / 128, (int)(y * 5) / 128));
    private int actorGeneration;
    private IReadOnlyList<RoadCell>? lastPreview, lastJourney;
    public void SetGrid(bool show) { if (grid == show) return; grid = show; roadRevision = -1; RebuildRoads(); }
    public void SetHover(RoadCell? cell, bool blocked)
    { if (hovered == cell && hoverBlocked == blocked) return; hovered = cell; hoverBlocked = blocked; RebuildOverlay(); }
    public void RefreshRoads() { roadRevision = -1; RebuildRoads(); RebuildNature(); }
    private bool InView(double x, double y, double extra = 70)
    {
        var p = Project(new(x, Field.GroundHeight(x * 5, y * 5) / MetersPerUnit, y)); return p.X >= -extra && p.Y >= -extra && p.X <= width + extra && p.Y <= height + extra;
    }
    private void Drape(MeshPrimitives batch, double x0, double y0, double x1, double y1, Color color, double offset = .003)
    {
        if (x1 <= x0 || y1 <= y0) return;
        x0 *= 5; y0 *= 5; x1 *= 5; y1 *= 5;
        foreach (var patch in visible)
        {
            if (decorationPatch != null && !ReferenceEquals(patch, decorationPatch)) continue;
            if (x1 < patch.Mesh.X * 128 || x0 > (patch.Mesh.X + 1) * 128 || y1 < patch.Mesh.Y * 128 || y0 > (patch.Mesh.Y + 1) * 128) continue;
            foreach (var face in patch.Mesh.Faces)
            {
                if (Math.Max(face.A.X, Math.Max(face.B.X, face.C.X)) < x0 || Math.Min(face.A.X, Math.Min(face.B.X, face.C.X)) > x1 ||
                   Math.Max(face.A.Y, Math.Max(face.B.Y, face.C.Y)) < y0 || Math.Min(face.A.Y, Math.Min(face.B.Y, face.C.Y)) > y1) continue;
                var points = MeshPrimitives.ClipRectangle(face, x0, y0, x1, y1);
                for (int i = 1; i + 1 < points.Count; i++) batch.Triangle(Convert(points[0], offset), Convert(points[i], offset), Convert(points[i + 1], offset), color);
            }
        }
    }
    private void Outline(MeshPrimitives batch, RoadCell cell, Color color, double inset = 0, double thickness = .018)
    {
        double x = cell.X + inset, y = cell.Y + inset, x1 = cell.X + 1 - inset, y1 = cell.Y + 1 - inset;
        Drape(batch, x, y, x1, y + thickness, color, .012); Drape(batch, x, y1 - thickness, x1, y1, color, .012);
        Drape(batch, x, y, x + thickness, y1, color, .012); Drape(batch, x1 - thickness, y, x1, y1, color, .012);
    }
    private void RebuildRoads()
    {
        if (Field == null || roadRevision == world.RoadNetwork.Revision && roadCityRevision == world.City.Revision) return;
        roadRevision = world.RoadNetwork.Revision; roadCityRevision = world.City.Revision; var group = new Model3DGroup();
        try
        {
            foreach (var patch in visible)
            {
                var cached = decorations.GetOrCreateValue(patch); var stamp = (roadRevision, world.City.Revision, grid);
                if (cached.Roads == null || cached.RoadStamp != stamp)
                {
                    decorationPatch = patch; cached.Roads = BuildRoadPatch(patch); cached.RoadStamp = stamp; RoadPatchBuildCount++;
                }
                group.Children.Add(cached.Roads);
            }
        }
        finally { decorationPatch = null; }
        group.Freeze(); roadVisual.Content = group;
    }
    private Model3DGroup BuildRoadPatch(Patch patch)
    {
        var batch = new MeshPrimitives(); var grids = new HashSet<RoadCell>();
        var construction = new RoadConstructionService(world);
        foreach (var road in world.Roads)
        {
            double x = road.Cell.X, y = road.Cell.Y;
            if ((x + 1.1) * 5 < patch.Mesh.X * 128 || (x - .1) * 5 > (patch.Mesh.X + 1) * 128 || (y + 1.1) * 5 < patch.Mesh.Y * 128 || (y - .1) * 5 > (patch.Mesh.Y + 1) * 128) continue;
            bool left = world.RoadNetwork.IsConnected(road.Cell, new(road.Cell.X - 1, road.Cell.Y));
            bool right = world.RoadNetwork.IsConnected(road.Cell, new(road.Cell.X + 1, road.Cell.Y));
            bool up = world.RoadNetwork.IsConnected(road.Cell, new(road.Cell.X, road.Cell.Y - 1));
            bool down = world.RoadNetwork.IsConnected(road.Cell, new(road.Cell.X, road.Cell.Y + 1));
            var asphalt = road.Type == RoadType.Dirt ? Color.FromRgb(158, 136, 100) : road.Type == RoadType.Highway ? Color.FromRgb(65, 79, 82) : Color.FromRgb(86, 100, 97);
            var shoulder = Color.FromRgb(195, 183, 144); var marking = Color.FromRgb(230, 226, 201);
            double x0 = left ? x : x + .325, x1 = right ? x + 1 : x + .675, y0 = up ? y : y + .325, y1 = down ? y + 1 : y + .675;
            if (road.Axis is RoadAxis.Horizontal or RoadAxis.Cross || left || right)
            {
                Drape(batch, x0, y + .285, x1, y + .715, shoulder, .002); Drape(batch, x0, y + .325, x1, y + .675, asphalt);
                for (double at = x + .08; at < x + .95; at += .31) Drape(batch, Math.Max(x0, at), y + .492, Math.Min(x1, at + .16), y + .508, marking, .004);
            }
            if (road.Axis is RoadAxis.Vertical or RoadAxis.Cross || up || down)
            {
                Drape(batch, x + .285, y0, x + .715, y1, shoulder, .002); Drape(batch, x + .325, y0, x + .675, y1, asphalt);
                for (double at = y + .08; at < y + .95; at += .31) Drape(batch, x + .492, Math.Max(y0, at), x + .508, Math.Min(y1, at + .16), marking, .004);
            }
            if (road.Direction == RoadDirection.OneWay && road.OneWayFrom is { } from)
            {
                int dx = road.Cell.X - from.X, dy = road.Cell.Y - from.Y;
                var center = new Point(x + .5, y + .5); var forward = new Vector(dx, dy); var side = new Vector(-dy, dx);
                var tip = center + forward * .17; var a = center - forward * .1 + side * .1; var b = center - forward * .1 - side * .1;
                var p1 = new Point3D(tip.X, SurfaceHeight(tip.X, tip.Y) + .006, tip.Y); var p2 = new Point3D(a.X, SurfaceHeight(a.X, a.Y) + .006, a.Y); var p3 = new Point3D(b.X, SurfaceHeight(b.X, b.Y) + .006, b.Y);
                batch.Triangle(p1, p2, p3, Color.FromRgb(244, 221, 140));
            }
            if (grid) foreach (var cell in RoadNetwork.AdjacentCells(road.Cell))
                    if (grids.Add(cell) && !world.RoadNetwork.Roads.ContainsKey(cell) && !world.City.Buildings.Any(b => b.Cell == cell) && construction.IsBuildable(cell)) Outline(batch, cell, Color.FromRgb(210, 193, 119), .02, .013);
        }
        return batch.Finish();
    }
    private void RebuildBuildings()
    {
        if (Field == null || cityRevision == world.City.Revision) return; cityRevision = world.City.Revision;
        var group = new Model3DGroup(); buildingBoxes.Clear();
        var aliveIds = world.City.Buildings.Select(b => b.Id).ToHashSet();
        foreach (var id in buildingInstances.Keys.Where(id => !aliveIds.Contains(id)).ToArray()) buildingInstances.Remove(id);
        foreach (var building in world.City.Buildings)
        {
            double x = building.Cell.X + .5, z = building.Cell.Y + .5;
            // Keep instances for the whole resident patch so panning within it cannot cull a tall facade.
            if (!StaticInView(x, z)) continue;
            int variant = (building.Cell.X * 17 + building.Cell.Y * 31) & 3;
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            foreach (double px in new[] { x - .34, x + .34 }) foreach (double py in new[] { z - .34, z + .34 })
                { double h = SurfaceHeight(px, py); low = Math.Min(low, h); high = Math.Max(high, h); }
            var key = BuildingAppearanceKey.From(building, variant);
            if (!buildingInstances.TryGetValue(building.Id, out var saved) || saved.X != x || saved.Z != z ||
                saved.Low != low || saved.High != high || saved.Appearance != key || saved.Transparent != BuildingsTransparent)
            {
                double level = high + .008; var foundation = new MeshPrimitives();
                foundation.Box(x - .35, z - .35, x + .35, z + .35, low - .02, level, Color.FromRgb(160, 151, 126), Color.FromRgb(187, 177, 147));
                if (!buildingModels.TryGetValue(key, out var model)) buildingModels[key] = model = CreateBuilding(building.Kind, variant, building.Housing);
                if (BuildingsTransparent)
                {
                    if (!transparentBuildingModels.TryGetValue(key, out var transparent))
                        transparentBuildingModels[key] = transparent = BuildingMaterials.Transparent(model);
                    model = transparent;
                }
                var instance = new Model3DGroup { Transform = new TranslateTransform3D(x, level, z) };
                instance.Children.Add(model); instance.Freeze();
                var bounds = instance.Bounds; bounds.Union(new Rect3D(x - .35, low, z - .35, .7, level - low + .001, .7));
                var foundationModel = foundation.Finish();
                var complete = new Model3DGroup(); complete.Children.Add(instance);
                complete.Children.Add(BuildingsTransparent ? BuildingMaterials.Transparent(foundationModel) : foundationModel); complete.Freeze();
                saved = (x, z, low, high, key, BuildingsTransparent, complete, bounds); buildingInstances[building.Id] = saved;
            }
            group.Children.Add(saved.Model); buildingBoxes.Add((building.Cell, saved.Bounds));
        }
        group.Freeze(); buildingVisual.Content = group;
    }
    private static Model3DGroup CreateBuilding(BuildingKind kind, int variant, HousingDetails? housing = null)
    {
        var b = new MeshPrimitives(); var wall = kind == BuildingKind.Workplace ? Color.FromRgb(180, 178, 158) :
            kind is BuildingKind.MedicalClinic or BuildingKind.MedicalHospital ? Color.FromRgb(200, 220, 230) :
            //цвета стен коммерческих зданий
            kind == BuildingKind.Shop ? Color.FromRgb(234, 220, 190) :
            kind == BuildingKind.Cafe ? Color.FromRgb(214, 192, 158) :
            kind == BuildingKind.GasStation ? Color.FromRgb(228, 224, 212) :
            //цвета стен предприятий стройиндустрии
            kind == BuildingKind.CementPlant ? Color.FromRgb(190, 190, 184) :
            kind == BuildingKind.ConcretePlant ? Color.FromRgb(176, 182, 188) :
            kind == BuildingKind.BrickFactory ? Color.FromRgb(176, 108, 86) :
            kind == BuildingKind.ConstructionCompany ? Color.FromRgb(214, 198, 160) : Color.FromRgb(226, 211, 173);
        var roof = kind == BuildingKind.Home ? variant % 3 == 0 ? Color.FromRgb(141, 94, 77) : variant % 3 == 1 ? Color.FromRgb(108, 132, 121) : Color.FromRgb(165, 113, 83) :
            kind == BuildingKind.MedicalClinic ? Color.FromRgb(110, 150, 170) : kind == BuildingKind.MedicalHospital ? Color.FromRgb(80, 120, 140) :
            //цвета крыш коммерческих зданий
            kind == BuildingKind.Shop ? Color.FromRgb(191, 86, 72) :
            kind == BuildingKind.Cafe ? Color.FromRgb(124, 84, 58) :
            kind == BuildingKind.GasStation ? Color.FromRgb(196, 74, 66) :
            //цвета крыш предприятий стройиндустрии
            kind == BuildingKind.CementPlant ? Color.FromRgb(112, 122, 130) :
            kind == BuildingKind.ConcretePlant ? Color.FromRgb(94, 108, 120) :
            kind == BuildingKind.BrickFactory ? Color.FromRgb(104, 82, 72) :
            kind == BuildingKind.ConstructionCompany ? Color.FromRgb(84, 122, 140) : Color.FromRgb(113, 129, 137);
        double h = kind switch
        {
            BuildingKind.Home => .38 + variant % 2 * .18,
            BuildingKind.Workplace => .45,
            BuildingKind.Shop => .38,
            BuildingKind.Cafe => .40,
            BuildingKind.GasStation => .14,
            BuildingKind.CementPlant => .50,
            BuildingKind.ConcretePlant => .48,
            BuildingKind.BrickFactory => .46,
            BuildingKind.ConstructionCompany => .42,
            _ => .67
        };
        if (housing != null)
        {
            h = .12 + housing.Floors * .30;
            wall = MeshPrimitives.Shade(wall, 1 - housing.AppearanceStage * .13);
        }
        if (kind is not (BuildingKind.BusStop or BuildingKind.GasStation)) b.Box(-.34, -.34, .34, .34, 0, h, wall, roof);
        if (kind == BuildingKind.Airport)
        {
            var runway = Color.FromRgb(79, 91, 96);
            b.Box(-.46, -.40, -.23, .40, .004, .018, runway, runway);
            for (double z = -.34; z < .34; z += .20) b.Box(-.35, z, -.33, z + .10, .02, .024, Color.FromRgb(232, 224, 192), Color.FromRgb(232, 224, 192));
            b.Box(.12, -.10, .29, .10, .02, .79, Color.FromRgb(205, 211, 199), Color.FromRgb(80, 119, 133));
            b.Box(.105, -.115, .305, .115, .70, .81, Color.FromRgb(80, 119, 133), Color.FromRgb(80, 119, 133));
        }
        else if (kind == BuildingKind.Seaport)
        {
            var pier = Color.FromRgb(102, 120, 122); var crane = Color.FromRgb(195, 149, 83);
            b.Box(-.45, -.40, -.25, .40, .008, .035, pier, pier);
            b.Box(-.08, -.04, -.02, .03, .03, .72, crane, crane);
            b.Box(-.37, -.04, .18, .01, .69, .73, crane, crane);
            b.Box(.13, -.03, .20, .00, .03, .70, crane, crane);
        }
        else if (kind == BuildingKind.BusStop)
        {
            var frame = Color.FromRgb(55, 119, 142); var glass = Color.FromArgb(170, 119, 186, 195);
            b.Box(-.29, -.10, .29, .10, .39, .44, frame, frame);
            b.Box(-.27, -.08, -.25, -.04, .08, .39, glass, glass);
            b.Box(-.27, .04, .25, .08, .08, .39, glass, glass);
            b.Box(-.32, -.14, .32, .14, .42, .47, Color.FromRgb(56, 103, 116), Color.FromRgb(56, 103, 116));
            b.Box(-.10, -.17, .10, -.13, .08, .10, Color.FromRgb(229, 184, 70), Color.FromRgb(229, 184, 70));
        }
        else if (kind == BuildingKind.TransitControlCenter)
        {
            b.Box(-.30, -.30, .30, .30, .62, .70, Color.FromRgb(138, 158, 162), Color.FromRgb(65, 101, 114));
            b.Box(-.08, -.34, .08, .34, .70, .83, Color.FromRgb(229, 184, 70), Color.FromRgb(229, 184, 70));
        }
        else if (kind == BuildingKind.Home && (housing == null || housing.Type == HousingType.Detached))
        {
            b.Quad(new(-.38, h, -.38), new(.38, h, -.38), new(.38, h + .24, 0), new(-.38, h + .24, 0), roof);
            b.Quad(new(-.38, h + .24, 0), new(.38, h + .24, 0), new(.38, h, .38), new(-.38, h, .38), MeshPrimitives.Shade(roof, .77));
            b.Triangle(new(.34, h, -.34), new(.34, h, .34), new(.34, h + .21, 0), MeshPrimitives.Shade(wall, .8));
            b.Triangle(new(-.34, h, -.34), new(-.34, h, .34), new(-.34, h + .21, 0), wall);
            b.Box(-.16, -.06, -.07, .04, h, h + .28, wall, roof);
        }
        else if (kind == BuildingKind.Workplace) b.Box(.08, .05, .23, .2, h, h + .3, wall, roof);
        else if (kind == BuildingKind.FactoryWorkshop)
        {
            var brick = Color.FromRgb(176, 132, 108);
            var smokestack = Color.FromRgb(122, 116, 110);
            var door = Color.FromRgb(96, 104, 112);
            var glass = Color.FromRgb(132, 158, 168);
            b.Box(-.34, -.34, .34, .34, 0, h, brick, roof);
            b.Box(.16, -.10, .28, .02, h, h + .55, smokestack, MeshPrimitives.Shade(smokestack, 1.15));
            b.Quad(new(-.10, .02, .341), new(.10, .02, .341), new(.10, .26, .341), new(-.10, .26, .341), door);
            b.Box(-.30, -.05, .12, .05, h + .01, h + .12, glass, MeshPrimitives.Shade(glass, 1.2));
        }
        else if (kind == BuildingKind.AutoPlant)
        {
            var body = Color.FromRgb(198, 204, 198);
            var vent = Color.FromRgb(112, 132, 140);
            var door = Color.FromRgb(84, 92, 100);
            var silo = Color.FromRgb(178, 182, 176);
            b.Box(-.40, -.30, .40, .30, 0, h * .7, body, roof);
            b.Box(-.10, -.10, .02, .02, h * .7, h * .7 + .42, vent, MeshPrimitives.Shade(vent, 1.15));
            b.Quad(new(-.12, .02, .301), new(.12, .02, .301), new(.12, .22, .301), new(-.12, .22, .301), door);
            b.Cone(.24, .18, h * .7, .12, .40, silo, 10);
        }
        //отдельный вид для магазина: навес и вывеска
        else if (kind == BuildingKind.Shop)
        {
            var awning = Color.FromRgb(191, 86, 72);
            b.Box(-.36, .34, .36, .42, .31, .35, awning, MeshPrimitives.Shade(awning, 1.15));
            b.Quad(new(-.22, .25, .342), new(.22, .25, .342), new(.22, .31, .342), new(-.22, .31, .342), Color.FromRgb(244, 226, 160));
        }
        //отдельный вид для кафе: навес и вывеска
        else if (kind == BuildingKind.Cafe)
        {
            var awning = Color.FromRgb(124, 84, 58);
            b.Box(-.32, .34, .30, .42, .33, .37, awning, MeshPrimitives.Shade(awning, 1.15));
            b.Box(-.10, .40, .14, .44, .37, .46, Color.FromRgb(232, 196, 120), Color.FromRgb(204, 160, 82));
        }
        //отдельный вид для заправки: павильон, колонка и навес
        else if (kind == BuildingKind.GasStation)
        {
            var canopy = Color.FromRgb(196, 74, 66);
            var column = Color.FromRgb(186, 190, 194);
            var pump = Color.FromRgb(220, 224, 228);
            b.Box(-.32, -.28, -.04, .10, 0, .14, wall, roof);
            b.Box(-.30, .18, -.24, .24, 0, .44, column, column);
            b.Box(.22, .18, .28, .24, 0, .44, column, column);
            b.Box(-.34, -.30, .34, .30, .44, .50, canopy, MeshPrimitives.Shade(canopy, 1.12));
            b.Box(.08, -.04, .18, .06, 0, .18, pump, roof);
            b.Box(.11, -.01, .15, .03, .18, .23, roof, roof);
        }
        //цементный завод: корпус и два силоса
        else if (kind == BuildingKind.CementPlant)
        {
            var silo = Color.FromRgb(188, 192, 194);
            b.Box(-.30, -.30, -.14, -.14, 0, .76, silo, roof);
            b.Box(-.06, -.30, .10, -.14, 0, .88, silo, roof);
            b.Cone(-.22, -.22, .76, .09, .08, roof, 8);
            b.Cone(.02, -.22, .88, .09, .08, roof, 8);
        }
        //бетонный завод: высокая башня и бункер
        else if (kind == BuildingKind.ConcretePlant)
        {
            var tower = Color.FromRgb(170, 176, 180);
            var bunker = Color.FromRgb(206, 194, 162);
            b.Box(-.28, -.30, -.08, -.10, 0, .78, tower, roof);
            b.Box(.02, -.28, .26, -.08, 0, .62, bunker, Color.FromRgb(160, 146, 112));
            b.Box(-.32, -.32, .30, -.26, .78, .82, tower, tower);
        }
        //кирпичный завод: корпус и труба
        else if (kind == BuildingKind.BrickFactory)
        {
            b.Box(.18, -.28, .28, -.18, 0, .82, Color.FromRgb(146, 84, 68), Color.FromRgb(96, 76, 68));
            b.Quad(new(-.22, .24, .342), new(.22, .24, .342), new(.22, .31, .342), new(-.22, .31, .342), Color.FromRgb(206, 148, 118));
        }
        //строительная организация: корпус и башенный кран
        else if (kind == BuildingKind.ConstructionCompany)
        {
            var crane = Color.FromRgb(230, 180, 60);
            b.Box(-.30, -.26, -.24, -.20, 0, .78, crane, crane);
            b.Box(-.30, -.26, .28, -.22, .74, .78, crane, crane);
            b.Box(.22, -.24, .26, -.20, .48, .74, crane, crane);
        }
        else if (kind is not (BuildingKind.Airport or BuildingKind.Seaport or BuildingKind.BusStop or BuildingKind.TransitControlCenter))
        {
            // Стандартное поведение для остальных зданий
            b.Box(-.11, -.11, .11, .11, h, h + .12, wall, roof);
        }
        var window = Color.FromRgb(83, 119, 129);
        for (int floor = 0; kind is not (BuildingKind.Airport or BuildingKind.Seaport or BuildingKind.BusStop or BuildingKind.TransitControlCenter or BuildingKind.GasStation) && floor < (housing?.Floors ?? (h > .5 ? 2 : 1)); floor++) for (int i = 0; i < 3; i++)
            {
                double at = -.25 + i * .19, y = .13 + floor * (housing != null ? .30 : .24);
                b.Quad(new(at, y, .341), new(at + .09, y, .341), new(at + .09, y + .12, .341), new(at, y + .12, .341), window);
                b.Quad(new(.341, y, at), new(.341, y, at + .09), new(.341, y + .12, at + .09), new(.341, y + .12, at), window);
            }
        if (kind is BuildingKind.MedicalClinic or BuildingKind.MedicalHospital)
        {
            var crossColor = Color.FromRgb(220, 50, 50); double crossZ = 0.342; double centerY = h * 0.6;
            b.Quad(new(-.04, centerY - .15, crossZ), new(.04, centerY - .15, crossZ), new(.04, centerY + .15, crossZ), new(-.04, centerY + .15, crossZ), crossColor);
            b.Quad(new(-.15, centerY - .04, crossZ), new(.15, centerY - .04, crossZ), new(.15, centerY + .04, crossZ), new(-.15, centerY + .04, crossZ), crossColor);
        }
        if (housing?.Type == HousingType.HighRise)
            for (int floor = 1; floor < housing.Floors; floor++)
                b.Box(-.2, .34, .2, .43, floor * .3 + .06, floor * .3 + .10, roof, wall);
        if (kind == BuildingKind.MedicalHospital)
        {
            b.Box(-.34, -.34, .34, .34, 0, .6, wall, roof);
            b.Box(-.1, -.1, .1, .1, .6, .8, wall, roof);
        }

        if (housing is { AppearanceStage: > 0 })
            for (int i = 0; i < housing.AppearanceStage * 3; i++)
                b.Quad(new(-.3 + i * .09, .04, .343), new(-.27 + i * .09, .04, .343),
                    new(-.22 + i * .09, .18, .343), new(-.25 + i * .09, .18, .343), Color.FromRgb(105, 98, 85));
        if (kind is not (BuildingKind.Airport or BuildingKind.Seaport or BuildingKind.BusStop or BuildingKind.TransitControlCenter or BuildingKind.GasStation))
            b.Quad(new(-.05, 0, .342), new(.05, 0, .342), new(.05, .19, .342), new(-.05, .19, .342), Color.FromRgb(106, 95, 79));
        return b.Finish();
    }
    public void RefreshNatureObjects()
    {
        if (Field == null || visible.Count == 0)
            return;

        foreach (var patch in visible)
        {
            var cached = decorations.GetOrCreateValue(patch);
            cached.Nature = null;
        }

        RebuildNature();
    }
    public void RefreshCity(Guid? selectedResident, IReadOnlyList<RoadCell>? route)
    {
        if (Field == null || visible.Count == 0) return;
        if (overviewModel != null && skylineRevision != world.City.Revision) RefreshTerrainSelection();
        bool natureDirty = cityRevision != world.City.Revision || roadRevision != world.RoadNetwork.Revision;
        RebuildRoads(); RebuildBuildings(); if (natureDirty) RebuildNature(); 
        actorGeneration++; incidentGeneration++;
        RebuildIncidents();
        foreach (var person in world.City.Residents)
            if (person.IsAlive && person.CurrentVehicleId == null && person.CurrentScheduledTripId == null &&
                person.Activity is not (ResidentActivity.Flying or ResidentActivity.Sailing) &&
                (person.Activity is ResidentActivity.Walking or ResidentActivity.WaitingForBus or ResidentActivity.Blocked || person.Id == selectedResident))
                Actor(person.Id, person.Position, 1, 0, true, VehicleKind.Car, person.Activity == ResidentActivity.Blocked);
        foreach (var vehicle in world.City.Vehicles)
            if (vehicle.IsOnRoad || vehicle.Kind == VehicleKind.Bus ||
                (vehicle.Kind is VehicleKind.FireTruck or VehicleKind.PoliceCar && vehicle.CurrentBuildingId == null))
                Actor(vehicle.Id, vehicle.Position, vehicle.HeadingX, vehicle.HeadingY, false, vehicle.Kind, vehicle.Journey?.Status == JourneyStatus.Blocked);
        foreach (var trip in world.City.ScheduledTransport.Trips.Where(t => t.Status == ScheduledTransportStatus.InTransit))
        {
            var origin = world.City.Buildings.FirstOrDefault(b => b.Id == trip.OriginTerminalId);
            var destination = world.City.Buildings.FirstOrDefault(b => b.Id == trip.DestinationTerminalId);
            if (origin is null || destination is null) continue;
            Actor(trip.Id, trip.Position, Math.Sign(destination.Cell.X - origin.Cell.X), Math.Sign(destination.Cell.Y - origin.Cell.Y),
                false, VehicleKind.Car, false, aircraft: trip.Mode == ScheduledTransportMode.Air, ship: trip.Mode == ScheduledTransportMode.Sea);
        }
        foreach (var actor in actors.Values) if (actor.Generation != actorGeneration) actor.Visual.Content = null;
        foreach (var (buildingId, visual) in incidentVisuals)
            if (visual.GetValue(IncidentGenProperty) is int g && g != incidentGeneration) visual.Content = null;
        var personSelected = world.City.Residents.FirstOrDefault(p => p.Id == selectedResident);
        var vehicleSelected = world.City.Vehicles.FirstOrDefault(v => v.Id == personSelected?.CurrentVehicleId);
        var journey = (vehicleSelected?.Journey ?? personSelected?.Journey)?.Route;
        if (selected != selectedResident || !ReferenceEquals(lastPreview, route) || !ReferenceEquals(lastJourney, journey))
        { selected = selectedResident; previewRoute = route; lastPreview = route; lastJourney = journey; RebuildOverlay(); }
    }

    private static readonly DependencyProperty IncidentGenProperty =
        DependencyProperty.RegisterAttached("IncidentGen", typeof(int), typeof(TerrainMeshScene), new PropertyMetadata(0));

    private void RebuildIncidents()
    {
        var activeFires = world.City.Fire.Incidents
            .Where(i => !i.IsTerminal)
            .GroupBy(i => i.TargetBuildingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Severity).First());

        var activePolice = world.City.Police.Incidents
            .Where(i => !i.IsTerminal)
            .GroupBy(i => i.TargetBuildingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Severity).First());

        var buildingById = world.City.Buildings.ToDictionary(b => b.Id);

        foreach (var (buildingId, fire) in activeFires)
        {
            if (!buildingById.TryGetValue(buildingId, out var building)) continue;
            var hasPolice = activePolice.TryGetValue(buildingId, out var police);
            IncidentMarker(buildingId, building.Cell, isFire: true, hasPolice: hasPolice,
                severity: (int)Math.Max((int)fire.Severity, hasPolice ? (int)police!.Severity : 0));
        }

        foreach (var (buildingId, police) in activePolice)
        {
            if (activeFires.ContainsKey(buildingId)) continue;
            if (!buildingById.TryGetValue(buildingId, out var building)) continue;
            IncidentMarker(buildingId, building.Cell, isFire: false, hasPolice: false, severity: (int)police.Severity);
        }
    }

    private void IncidentMarker(Guid buildingId, RoadCell cell, bool isFire, bool hasPolice, int severity)
    {
        double x = cell.X + .5, z = cell.Y + .5;
        if (!InView(x, z)) return;

        if (!incidentVisuals.TryGetValue(buildingId, out var visual))
        {
            visual = new ModelVisual3D();
            incidentVisuals[buildingId] = visual;
            View.Children.Add(visual);
        }

        visual.SetValue(IncidentGenProperty, incidentGeneration);

        double baseY = buildingBoxes.FirstOrDefault(b => b.Cell == cell).Box is { IsEmpty: false } box
            ? box.Y + box.SizeY + .03
            : SurfaceHeight(x, z) + .75;

        double pulse = .85 + .25 * Math.Sin(Environment.TickCount64 * .008 + buildingId.GetHashCode());
        double scale = (1.0 + severity * .18) * pulse;

        var b = new MeshPrimitives();
        if (isFire)
        {
            double fh = .26 * scale;
            b.Cone(0, 0, 0, .14 * scale, fh, Color.FromArgb(230, 255, 110, 20));
            b.Cone(.11, .06, 0, .09 * scale, fh * .75, Color.FromArgb(220, 255, 175, 40));
            b.Cone(-.10, -.05, 0, .09 * scale, fh * .75, Color.FromArgb(220, 240, 75, 25));

            double sy = fh + .06;
            b.Cone(-.03, .02, sy, .11 * scale, .22 * scale, Color.FromArgb(145, 75, 78, 84));
            b.Cone(.05, -.03, sy + .14, .14 * scale, .25 * scale, Color.FromArgb(120, 95, 98, 104));
        }

        if (!isFire || hasPolice)
        {
            double py = isFire ? .55 : 0;
            double radius = .13 * scale;
            b.Cone(0, 0, py, radius, .18 * scale, Color.FromArgb(215, 55, 130, 255));
            b.Cone(0, 0, py + .14 * scale, radius * .85, .14 * scale, Color.FromArgb(215, 245, 65, 65));
        }

        var model = b.Finish();
        var group = new Model3DGroup { Transform = new TranslateTransform3D(x, baseY, z) };
        group.Children.Add(model);
        visual.Content = group;
    }

    private void Actor(Guid id, MapPosition position, int dx, int dy, bool person, VehicleKind kind, bool blocked, bool aircraft = false, bool ship = false)
    {
        if (!InView(position.X, position.Y)) return;
        if (!actors.TryGetValue(id, out var actor))
        { actor = new(); actors[id] = actor; View.Children.Add(actor.Visual); }
        if (!actorModels.TryGetValue((person, kind, blocked, aircraft, ship), out var model))
            actorModels[(person, kind, blocked, aircraft, ship)] = model = CreateActor(person, kind, blocked, aircraft, ship);
        if (!ReferenceEquals(actor.Visual.Content, model)) actor.Visual.Content = model;
        actor.Generation = actorGeneration; actor.Person = person;
        if (dx == 0 && dy == 0) dx = 1;
        double angle = Math.Atan2(dy, dx), difference = Math.Atan2(Math.Sin(angle - actor.Angle), Math.Cos(angle - actor.Angle));
        actor.Angle = actor.Initialized ? actor.Angle + difference * .3 : angle; actor.Initialized = true;
        double side = person ? .24 : .0875, x = position.X - Math.Sin(actor.Angle) * side, z = position.Y + Math.Cos(actor.Angle) * side;
        double h = SurfaceHeight(x, z) + (aircraft ? 1.2 : ship ? .04 : .008); var matrix = Matrix3D.Identity;
        bool large = kind is VehicleKind.Bus or VehicleKind.FireTruck;
        if (!person)
        {
            double c = Math.Cos(actor.Angle), s = Math.Sin(actor.Angle), radius = aircraft ? .35 : ship ? .30 : large ? .22 : .135;
            var forward = new Vector3D(c, (SurfaceHeight(x + c * radius, z + s * radius) - SurfaceHeight(x - c * radius, z - s * radius)) / (radius * 2), s); forward.Normalize();
            double wide = aircraft ? .12 : ship ? .14 : large ? .0525 : .0425;
            var sideways = new Vector3D(-s, (SurfaceHeight(x - s * wide, z + c * wide) - SurfaceHeight(x + s * wide, z - c * wide)) / (wide * 2), c);
            var up = Vector3D.CrossProduct(sideways, forward); up.Normalize(); sideways = Vector3D.CrossProduct(forward, up); sideways.Normalize();
            matrix = new(forward.X, forward.Y, forward.Z, 0, up.X, up.Y, up.Z, 0, sideways.X, sideways.Y, sideways.Z, 0, 0, 0, 0, 1);
        }
        matrix.OffsetX = x; matrix.OffsetY = h; matrix.OffsetZ = z;
        if (actor.Transform.Matrix != matrix) actor.Transform.Matrix = matrix;
        double half = person ? .05 : aircraft ? .38 : ship ? .34 : large ? .24 : .15;
        actor.Bounds = new(x - half, h, z - half, half * 2, person ? .2 : aircraft ? .2 : .15, half * 2);
    }
    private static Model3DGroup CreateActor(bool person, VehicleKind kind, bool blocked, bool aircraft, bool ship)
    {
        var b = new MeshPrimitives();
        if (person)
        {
            b.Box(-.02, -.015, .02, .015, 0, .07, Color.FromRgb(66, 79, 89), Color.FromRgb(66, 79, 89));
            b.Box(-.03, -.023, .03, .023, .06, .14, blocked ? Color.FromRgb(213, 100, 82) : Color.FromRgb(227, 182, 99), Color.FromRgb(224, 193, 133));
            b.Box(-.026, -.026, .026, .026, .14, .19, Color.FromRgb(232, 210, 169), Color.FromRgb(111, 95, 77));
        }
        else if (aircraft)
        {
            var body = Color.FromRgb(218, 228, 223); var wing = Color.FromRgb(83, 158, 194);
            b.Box(-.34, -.025, .34, .025, .02, .055, body, Color.FromRgb(242, 240, 218));
            b.Box(-.12, -.23, .08, .23, .045, .065, wing, MeshPrimitives.Shade(wing, 1.2));
            b.Box(-.29, -.12, -.20, .12, .05, .07, wing, MeshPrimitives.Shade(wing, 1.2));
            b.Box(.08, -.018, .22, .018, .025, .048, Color.FromRgb(74, 105, 117), Color.FromRgb(74, 105, 117));
        }
        else if (ship)
        {
            var hull = Color.FromRgb(48, 113, 143); var deck = Color.FromRgb(224, 222, 201);
            b.Box(-.30, -.15, .20, .15, .005, .045, hull, hull);
            b.Box(-.22, -.105, .13, .105, .045, .105, deck, Color.FromRgb(89, 143, 162));
            b.Box(-.04, -.055, .045, .055, .105, .20, Color.FromRgb(232, 224, 197), Color.FromRgb(232, 224, 197));
            b.Box(-.015, -.012, .015, .012, .20, .36, Color.FromRgb(190, 141, 78), Color.FromRgb(190, 141, 78));
        }
        else
        {
            bool bus = kind == VehicleKind.Bus;
            bool fire = kind == VehicleKind.FireTruck;
            bool police = kind == VehicleKind.PoliceCar;
            double half = bus ? .22 : fire ? .19 : .135;
            double wide = bus ? .0525 : fire ? .05 : .0425;
            double h = bus ? .13 : fire ? .12 : .085;
            var color = blocked ? Color.FromRgb(207, 103, 84)
                : fire ? Color.FromRgb(210, 46, 42)
                : police ? Color.FromRgb(42, 92, 180)
                : bus ? Color.FromRgb(93, 156, 143)
                : Color.FromRgb(112, 151, 178);
            b.Box(-half, -wide, half, wide, 0, h, color, MeshPrimitives.Shade(color, 1.2));
            if (fire || police)
            {
                var beacon = fire ? Color.FromRgb(64, 156, 255) : Color.FromRgb(235, 65, 65);
                b.Box(.03, -.025, .09, .025, h, h + .035, beacon, beacon);
            }
            for (double x = -half + .02; x < half - .025; x += .065)
                b.Quad(new(x, h * .4, wide + .001), new(x + .04, h * .4, wide + .001), new(x + .04, h * .85, wide + .001), new(x, h * .85, wide + .001), Color.FromRgb(64, 98, 108));
        }
        return b.Finish();
    }
    private void RebuildNature()
    {
        var group = new Model3DGroup();
        var occupied = world.Roads.Select(r => r.Cell).Concat(world.City.Buildings.Select(b => b.Cell)).ToHashSet();
        foreach (var patch in visible)
        {
            var cached = decorations.GetOrCreateValue(patch);
            var stamp = (world.RoadNetwork.Revision, world.City.Revision, Zoom >= 3);
            if (cached.Nature == null || cached.NatureStamp != stamp)
            {
                var batch = new MeshPrimitives();
                if (Zoom >= 3)
                    for (int x = patch.Mesh.X * 128 + 6; x < Math.Min(Field.Width, (patch.Mesh.X + 1) * 128); x += 16)
                        for (int y = patch.Mesh.Y * 128 + 6; y < Math.Min(Field.Height, (patch.Mesh.Y + 1) * 128); y += 16)
                        {
                            var cell = Field.Cell(x, y); double random = PainterlyTerrain.Hash(x, y, world.Seed);
                            if (cell.Terrain is TerrainType.Water or TerrainType.Mountains || random > (cell.Terrain == TerrainType.Forest ? .8 : .015)) continue;
                            int cx = x / 5, cy = y / 5; bool blocked = false;
                            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (occupied.Contains(new(cx + dx, cy + dy))) blocked = true;
                            if (blocked) continue; double px = x / 5.0, pz = y / 5.0, h = SurfaceHeight(px, pz);
                            batch.Box(px - .023, pz - .023, px + .023, pz + .023, h, h + .38, Color.FromRgb(116, 100, 74), Color.FromRgb(116, 100, 74));
                            batch.Cone(px, pz, h + .17, .25, .65, random < .3 ? Color.FromRgb(91, 128, 102) : Color.FromRgb(129, 152, 107));
                        }
                cached.Nature = batch.Finish(); cached.NatureStamp = stamp; NaturePatchBuildCount++;
            }
            group.Children.Add(cached.Nature);
        }
        var placedObjects = new MeshPrimitives();


        // Парки
        foreach (var park in world.Parks)
        {
            Drape(
                placedObjects,
                park.X,
                park.Y,
                park.X + park.Width,
                park.Y + park.Height,
                Color.FromRgb(91, 145, 75),
                0.025);
        }

        // Велодорожки
        foreach (var path in world.BicyclePaths)
        {
            double roadWidth = 0.25;

            double x1 = path.X;
            double y1 = path.Y;
            double x2 = path.X + path.Width;
            double y2 = path.Y + path.Height;

            if (path.IsHorizontal)
            {
                double centerY = path.Y + path.Height / 2.0;
                y1 = centerY - roadWidth / 2.0;
                y2 = centerY + roadWidth / 2.0;
            }
            else
            {
                double centerX = path.X + path.Width / 2.0;
                x1 = centerX - roadWidth / 2.0;
                x2 = centerX + roadWidth / 2.0;
            }

            // Основное покрытие
            Drape(
                placedObjects,
                x1, y1, x2, y2,
                Color.FromRgb(220, 75, 45),
                0.035);

            // Пунктирная разметка
            double dashLength = 0.25;
            double dashGap = 0.20;
            double lineWidth = 0.025;

            if (path.IsHorizontal)
            {
                double centerY = path.Y + path.Height / 2.0;

                for (double x = path.X + 0.1;
                     x < path.X + path.Width - 0.05;
                     x += dashLength + dashGap)
                {
                    double endX = Math.Min(x + dashLength, path.X + path.Width - 0.05);

                    Drape(
                        placedObjects,
                        x,
                        centerY - lineWidth / 2,
                        endX,
                        centerY + lineWidth / 2,
                        Color.FromRgb(255, 240, 220),
                        0.045);
                }
            }
            else
            {
                double centerX = path.X + path.Width / 2.0;

                for (double y = path.Y + 0.1;
                     y < path.Y + path.Height - 0.05;
                     y += dashLength + dashGap)
                {
                    double endY = Math.Min(y + dashLength, path.Y + path.Height - 0.05);

                    Drape(
                        placedObjects,
                        centerX - lineWidth / 2,
                        y,
                        centerX + lineWidth / 2,
                        endY,
                        Color.FromRgb(255, 240, 220),
                        0.045);
                }
            }
        }

        // Озеленение
        foreach (var greenery in world.GreeneryAreas)
        {
            Drape(
                placedObjects,
                greenery.X,
                greenery.Y,
                greenery.X + greenery.Width,
                greenery.Y + greenery.Height,
                Color.FromRgb(65, 165, 95),
                0.035);
        }

        // Пруды
        foreach (var pond in world.Ponds)
        {
            Drape(
                placedObjects,
                pond.X,
                pond.Y,
                pond.X + pond.Width,
                pond.Y + pond.Height,
                Color.FromRgb(65, 155, 205),
                0.04);
        }

        // Посаженные пользователем деревья
        foreach (var tree in world.PlacedTrees)
        {
            double px = tree.X + 0.5;
            double pz = tree.Y + 0.5;
            double h = SurfaceHeight(px, pz);

            // Ствол
            double trunkHeight = 0.35;
            double trunkWidth = 0.035;

            placedObjects.Box(
                px - trunkWidth,
                pz - trunkWidth,
                px + trunkWidth,
                pz + trunkWidth,
                h,
                h + trunkHeight,
                Color.FromRgb(116, 85, 55),
                Color.FromRgb(116, 85, 55));

            switch (tree.Type)
            {
                case TreeModelType.Spruce:
                    // Ель — коническая крона
                    placedObjects.Cone(
                        px, pz,
                        h + trunkHeight,
                        0.25,
                        0.65,
                        Color.FromRgb(55, 115, 75),
                        8);
                    break;

                case TreeModelType.Deciduous:
                    // Лиственное дерево — широкая крона
                    placedObjects.Cone(
                        px, pz,
                        h + trunkHeight,
                        0.32,
                        0.45,
                        Color.FromRgb(75, 145, 75),
                        12);
                    break;

                case TreeModelType.Poplar:
                    // Тополь — высокая узкая крона
                    placedObjects.Cone(
                        px, pz,
                        h + trunkHeight,
                        0.14,
                        0.85,
                        Color.FromRgb(65, 125, 80),
                        8);
                    break;
            }
        }

        group.Children.Add(placedObjects.Finish());
        group.Freeze(); natureVisual.Content = group;
        RebuildResources();
    }
    private void RebuildResources()
    {
        if (!resourcesVisible)
        {
            resourceVisual.Content = null;
            return;
        }
        var group = new Model3DGroup();

        var deposits = world.ResourceDeposits.ToDictionary(
            deposit => deposit.Id);

        foreach (var patch in visible)
        {
            var cached = decorations.GetOrCreateValue(patch);

            if (cached.Resources == null)
            {
                var batch = new MeshPrimitives();

                foreach (var face in patch.Mesh.Faces)
                {
                    double x = (face.A.X + face.B.X + face.C.X) / 3;
                    double y = (face.A.Y + face.B.Y + face.C.Y) / 3;

                    var cell = Field.Cell(x, y);

                    if (cell.ResourceDepositId == 0 ||
                        !deposits.TryGetValue(cell.ResourceDepositId, out var deposit))
                        continue;

                    Color resourceColor = deposit.Type switch
                    {
                        ResourceType.Stone => Color.FromRgb(125, 130, 135),
                        ResourceType.Iron => Color.FromRgb(165, 85, 65),
                        ResourceType.Copper => Color.FromRgb(205, 125, 65),
                        ResourceType.Oil => Color.FromRgb(65, 60, 55),
                        ResourceType.Gas => Color.FromRgb(135, 95, 175),
                        _ => Colors.Transparent
                    };

                    if (resourceColor == Colors.Transparent)
                        continue;

                    var terrainColor = Field.MaterialAt(x, y);

                    Color finalColor = Color.FromRgb(
                        (byte)(terrainColor.R * 0.45 + resourceColor.R * 0.55),
                        (byte)(terrainColor.G * 0.45 + resourceColor.G * 0.55),
                        (byte)(terrainColor.B * 0.45 + resourceColor.B * 0.55));

                    batch.Triangle(
                        Convert(face.A, 0.012),
                        Convert(face.B, 0.012),
                        Convert(face.C, 0.012),
                        finalColor);
                }

                cached.Resources = batch.Finish();
            }

            group.Children.Add(cached.Resources);
        }

        group.Freeze();
        resourceVisual.Content = group;
    }
    private void RebuildOverlay()
    {
        if (Field == null) return; var batch = new MeshPrimitives();
        if (hovered is { } cell) Outline(batch, cell, hoverBlocked ? Color.FromRgb(225, 120, 94) : Color.FromRgb(244, 226, 161), .015, .025);
        DrawRoute(previewRoute, Color.FromRgb(187, 218, 135)); DrawRoute(lastJourney, Color.FromRgb(231, 175, 88));
        overlayVisual.Content = batch.Finish();
        void DrawRoute(IReadOnlyList<RoadCell>? route, Color color)
        {
            if (route == null) return;
            for (int i = 0; i + 1 < route.Count; i++)
            {
                var a = route[i]; var b = route[i + 1]; if (!InView(a.X + .5, a.Y + .5)) continue;
                if (a.Y == b.Y) Drape(batch, Math.Min(a.X, b.X) + .5, a.Y + .48, Math.Max(a.X, b.X) + .5, a.Y + .52, color, .015);
                else Drape(batch, a.X + .48, Math.Min(a.Y, b.Y) + .5, a.X + .52, Math.Max(a.Y, b.Y) + .5, color, .015);
            }
        }
    }
    public RoadCell? PickBuilding(Point screen)
    {
        var ray = Ray(screen); double nearest = PickGround(screen) is { } ground ? (ground - ray.Origin).Length + .02 : double.PositiveInfinity; RoadCell? result = null;
        foreach (var item in buildingBoxes) if (MeshPrimitives.RayBox(ray.Origin, ray.Direction, item.Box) is { } t && t < nearest) { nearest = t; result = item.Cell; }
        return result;
    }
    public IReadOnlyList<RoadCell> PickBuildings(Point screen)
    {
        var ray = Ray(screen);
        double groundDistance = PickGround(screen) is { } ground ? (ground - ray.Origin).Length + .02 : double.PositiveInfinity;
        return buildingBoxes.Select(item => (item.Cell, Distance: MeshPrimitives.RayBox(ray.Origin, ray.Direction, item.Box)))
            .Where(item => item.Distance is { } distance && distance <= groundDistance)
            .OrderBy(item => item.Distance).Select(item => item.Cell).Distinct().ToArray();
    }
    public Guid? PickResident(Point screen)
    {
        var ray = Ray(screen); double nearest = PickGround(screen) is { } ground ? (ground - ray.Origin).Length + .02 : double.PositiveInfinity; Guid? result = null;
        foreach (var item in buildingBoxes) if (MeshPrimitives.RayBox(ray.Origin, ray.Direction, item.Box) is { } t && t < nearest) nearest = t;
        foreach (var (id, actor) in actors)
            if (actor.Visual.Content != null && MeshPrimitives.RayBox(ray.Origin, ray.Direction, actor.Bounds) is { } t && t < nearest)
            { nearest = t; result = actor.Person ? id : world.City.Residents.FirstOrDefault(p => p.IsAlive && p.CurrentVehicleId == id)?.Id; }
        return result;
    }
}
