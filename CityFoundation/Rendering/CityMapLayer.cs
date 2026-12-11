using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Library.Models;
using Library.Population;
using Library.Transport;

namespace CityFoundation.Rendering;

/// <summary>Cached upright sprites, a shared ground projection and stable depth ordering. Models remain X/Y.</summary>
public sealed class CityMapLayer : FrameworkElement
{
    private readonly World world;
    private readonly double cellPixels;
    private readonly VisualCollection visuals;
    private readonly DrawingVisual ground = new(), preview = new(), selectedRoute = new(), selection = new(); 
    private readonly TranslateTransform selectionPosition = new();
    private readonly Dictionary<Guid, ActorVisual> actors = new();
    private readonly List<SceneItem> scene = new();
    private readonly Dictionary<BuildingAppearanceKey, Drawing> buildingSprites = new();
    private readonly Dictionary<(ActorKind Kind, int X, int Y), Drawing> actorSprites = new();
    private IReadOnlyList<RoadCell>? previousPreview, previousSelectedRoute;
    private CityState? previousCity;
    private long buildingRevision = -1, lastTimestamp, order;
    private int buildingCount = -1, generation;
    public bool BuildingsTransparent { get; private set; }
    internal bool ShowParkedVehicles { get; set; }
    public void SetBuildingsTransparent(bool transparent)
    {
        if (BuildingsTransparent == transparent) return;
        BuildingsTransparent = transparent;
        foreach (var item in scene.Where(item => item.Cell != null)) item.Visual.Opacity = transparent ? .22 : 1;
    }
    public CityMapLayer(World world, double cellPixels)
    {
        this.world = world; this.cellPixels = cellPixels;
        visuals = new VisualCollection(this) { ground, preview, selectedRoute, selection };
        selection.Transform = selectionPosition;
        using var dc = selection.RenderOpen();
        dc.DrawEllipse(null, Pen(Brushes.Ivory, .018), new Point(), .15 * cellPixels, .15 * cellPixels);
        selection.Opacity = 0;
    }
    protected override int VisualChildrenCount => visuals.Count;
    protected override Visual GetVisualChild(int index) => visuals[index];
    public RoadCell? PickBuilding(Point groundPoint)
    {
        for (int i = scene.Count - 1; i >= 0; i--)
            if (scene[i].Cell is { } cell && Contains(scene[i], groundPoint)) return cell;
        return null;
    }
    public IReadOnlyList<RoadCell> PickBuildings(Point groundPoint) => scene.AsEnumerable().Reverse()
        .Where(item => item.Cell != null && Contains(item, groundPoint)).Select(item => item.Cell!.Value).Distinct().ToArray();
    public Guid? PickResident(Point groundPoint)
    {
        for (int i = scene.Count - 1; i >= 0; i--)
        {
            if (!Contains(scene[i], groundPoint)) continue;
            if (scene[i].Cell != null) return null;
            if (scene[i] is ActorVisual actor && actor.Visual.Opacity > 0)
                return actor.Kind is ActorKind.Person or ActorKind.BlockedPerson ? actor.Id : world.City.Residents.FirstOrDefault(p => p.IsAlive && p.CurrentVehicleId == actor.Id)?.Id;
        }
        return null;
    }
    internal Guid? PickVehicle(Point groundPoint)
    {
        for (int i = scene.Count - 1; i >= 0; i--)
        {
            if (!Contains(scene[i], groundPoint)) continue;
            if (scene[i].Cell != null) return null;
            if (scene[i] is ActorVisual actor && actor.Visual.Opacity > 0 &&
                actor.Kind is ActorKind.Car or ActorKind.BlockedCar or ActorKind.Bus or ActorKind.BlockedBus or
                    ActorKind.FireTruck or ActorKind.BlockedFireTruck or ActorKind.PoliceCar or ActorKind.BlockedPoliceCar)
                return actor.Id;
        }
        return null;
    }
    private static bool Contains(SceneItem item, Point point) => item.Visual.Transform.Inverse is { } inverse && item.Visual.ContentBounds.Contains(inverse.Transform(point));
    public void Refresh(Guid? selectedResident, IReadOnlyList<RoadCell>? route)
    {
        long now = Stopwatch.GetTimestamp();
        double seconds = lastTimestamp == 0 ? 1.0 / 60 : Math.Clamp((now - lastTimestamp) / (double)Stopwatch.Frequency, 0, .1);
        lastTimestamp = now;
        if (!ReferenceEquals(previousCity, world.City) || buildingRevision != world.City.Revision || buildingCount != world.City.Buildings.Count)
        {
            previousCity = world.City; buildingRevision = world.City.Revision; buildingCount = world.City.Buildings.Count;
            RebuildBuildings();
            RedrawGround();
        }
        if (!ReferenceEquals(previousPreview, route))
        { previousPreview = route; DrawRoute(preview, route, Brushes.LightGreen); }
        Resident? selectedPerson = null;
        Vehicle? selectedVehicle = null;
        generation++;
        foreach (var person in world.City.Residents)
        {
            if (person.Id == selectedResident) selectedPerson = person;
            if (!person.IsAlive || person.CurrentVehicleId != null || person.CurrentScheduledTripId != null ||
                person.Activity is ResidentActivity.Flying or ResidentActivity.Sailing ||
                person.Activity is not (ResidentActivity.Walking or ResidentActivity.WaitingForBus or ResidentActivity.Blocked) && person.Id != selectedResident) continue;
            var heading = Heading(person.Journey);
            UpdateActor(person.Id, person.Position, heading.X, heading.Y, person.Activity == ResidentActivity.Blocked ? ActorKind.BlockedPerson : ActorKind.Person, seconds);
        }
        foreach (var vehicle in world.City.Vehicles)
        {
            if (vehicle.Id == selectedPerson?.CurrentVehicleId) selectedVehicle = vehicle;
            bool activeEmergency = vehicle.Kind is VehicleKind.FireTruck or VehicleKind.PoliceCar && vehicle.CurrentBuildingId == null;
            if (!vehicle.IsOnRoad && vehicle.Kind != VehicleKind.Bus && !activeEmergency && !ShowParkedVehicles) continue;
            bool blocked = world.City.Incidents.IsBroken(vehicle.Id) || vehicle.Journey?.Status == JourneyStatus.Blocked;
            var kind = vehicle.Kind switch
            {
                VehicleKind.Bus => blocked ? ActorKind.BlockedBus : ActorKind.Bus,
                VehicleKind.FireTruck => blocked ? ActorKind.BlockedFireTruck : ActorKind.FireTruck,
                VehicleKind.PoliceCar => blocked ? ActorKind.BlockedPoliceCar : ActorKind.PoliceCar,
                _ => blocked ? ActorKind.BlockedCar : ActorKind.Car
            };
            UpdateActor(vehicle.Id, vehicle.Position, vehicle.HeadingX, vehicle.HeadingY, kind, seconds);
        }
        foreach (var trip in world.City.ScheduledTransport.Trips.Where(t => t.Status == ScheduledTransportStatus.InTransit))
        {
            var origin = world.City.Buildings.FirstOrDefault(b => b.Id == trip.OriginTerminalId);
            var destination = world.City.Buildings.FirstOrDefault(b => b.Id == trip.DestinationTerminalId);
            if (origin is null || destination is null) continue;
            int dx = Math.Sign(destination.Cell.X - origin.Cell.X), dy = Math.Sign(destination.Cell.Y - origin.Cell.Y);
            UpdateActor(trip.Id, trip.Position, dx, dy, trip.Mode == ScheduledTransportMode.Air ? ActorKind.Aircraft : ActorKind.Ship, seconds);
        }
        foreach (var actor in actors.Values)
            if (actor.Generation != generation && actor.Visual.Opacity != 0) actor.Visual.Opacity = 0;
        scene.Sort(DepthComparer.Instance);
        for (int i = 0; i < scene.Count; i++)
        {
            int target = i + 3;
            if (ReferenceEquals(visuals[target], scene[i].Visual)) continue;
            visuals.Remove(scene[i].Visual); visuals.Insert(target, scene[i].Visual);
        }
        RedrawGround();
        var chosenRoute = (selectedVehicle?.Journey ?? selectedPerson?.Journey)?.Route;
        if (!ReferenceEquals(previousSelectedRoute, chosenRoute))
        { previousSelectedRoute = chosenRoute; DrawRoute(selectedRoute, chosenRoute, Brushes.Orange); }
        if (selectedPerson is { IsAlive: true })
        {
            var id = selectedVehicle?.Id ?? selectedPerson.Id;
            var point = actors.TryGetValue(id, out var actor) && actor.Visual.Opacity != 0 ? actor.Position : Point(selectedPerson.Position);
            selectionPosition.X = point.X; selectionPosition.Y = point.Y; selection.Opacity = 1;
        }
        else selection.Opacity = 0;
    }
    private void RebuildBuildings()
    {
        for (int i = scene.Count - 1; i >= 0; i--)
            if (scene[i] is not ActorVisual) { visuals.Remove(scene[i].Visual); scene.RemoveAt(i); }
        using var dc = ground.RenderOpen();
        var entrance = Pen(new SolidColorBrush(Color.FromRgb(200, 186, 150)), .10);
        var woodworkingIds = world.City.Woodworking.Select(complex => complex.BuildingId).ToHashSet();
        foreach (var building in world.City.Buildings)
        {
            var item = new SceneItem { Order = order++, Cell = building.Cell };
            item.Visual.Opacity = BuildingsTransparent ? .22 : 1;
            var center = Center(building.Cell); item.Translation.X = center.X; item.Translation.Y = center.Y;
            item.Depth = center.X + center.Y;
            int variant = (building.Cell.X * 17 + building.Cell.Y * 31) & 3;
            var key = BuildingAppearanceKey.From(building, variant, woodworkingIds.Contains(building.Id));
            if (!buildingSprites.TryGetValue(key, out var sprite))
                buildingSprites[key] = sprite = key.IsWoodworking ? WoodworkingBuildingModel.CreateSprite(cellPixels) :
                    StylizedArt.Building(building.Kind, variant, cellPixels, building.Housing);
            using (var drawing = item.Visual.RenderOpen()) drawing.DrawDrawing(sprite);
            visuals.Insert(visuals.Count - 1, item.Visual); scene.Add(item);
            dc.DrawLine(entrance, center, Center(building.Entrance));

            RedrawGround();
        }
    }

    private void RedrawGround()
    {
        using var dc = ground.RenderOpen();
        var entrance = Pen(new SolidColorBrush(Color.FromRgb(200, 186, 150)), .10);
        foreach (var building in world.City.Buildings)
        {
            var center = Center(building.Cell);
            dc.DrawLine(entrance, center, Center(building.Entrance));
        }

        var buildingById = world.City.Buildings.ToDictionary(b => b.Id);
        double pulse = .85 + .25 * Math.Sin(Environment.TickCount64 * .008);

        var firePen = Pen(new SolidColorBrush(Color.FromRgb(235, 75, 35)), .035);
        var fireFill = new SolidColorBrush(Color.FromArgb(190, 255, 120, 30));
        fireFill.Freeze();

        var policePen = Pen(new SolidColorBrush(Color.FromRgb(55, 130, 255)), .035);
        var policeFill = new SolidColorBrush(Color.FromArgb(190, 235, 65, 65));
        policeFill.Freeze();

        foreach (var fire in world.City.Fire.Incidents.Where(i => !i.IsTerminal))
        {
            if (!buildingById.TryGetValue(fire.TargetBuildingId, out var building)) continue;
            var center = Center(building.Cell);
            double r = (.22 + (int)fire.Severity * .04) * pulse * cellPixels;
            dc.DrawEllipse(fireFill, firePen, center, r, r);
        }

        foreach (var police in world.City.Police.Incidents.Where(i => !i.IsTerminal))
        {
            if (!buildingById.TryGetValue(police.TargetBuildingId, out var building)) continue;
            var center = Center(building.Cell);
            bool hasFire = world.City.Fire.Incidents.Any(f => !f.IsTerminal && f.TargetBuildingId == police.TargetBuildingId);
            var pos = hasFire ? new Point(center.X + .18 * cellPixels, center.Y - .18 * cellPixels) : center;
            double r = (.18 + (int)police.Severity * .035) * pulse * cellPixels;
            dc.DrawEllipse(policeFill, policePen, pos, r, r);
        }
    }

    private void UpdateActor(Guid id, MapPosition position, int dx, int dy, ActorKind kind, double seconds)
    {
        if (!actors.TryGetValue(id, out var actor))
        {
            actor = new ActorVisual { Order = order++, Id = id }; actors.Add(id, actor); scene.Add(actor);
            visuals.Insert(visuals.Count - 1, actor.Visual);
        }
        if (dx == 0 && dy == 0) dx = 1;
        actor.Generation = generation;
        if (actor.Kind != kind || actor.Dx != dx || actor.Dy != dy)
        {
            actor.Kind = kind; actor.Dx = dx; actor.Dy = dy;
            if (!actorSprites.TryGetValue((kind, dx, dy), out var sprite))
                actorSprites[(kind, dx, dy)] = sprite = StylizedArt.Actor(
                    kind is ActorKind.Person or ActorKind.BlockedPerson,
                    kind is ActorKind.Bus or ActorKind.BlockedBus,
                    kind is ActorKind.BlockedPerson or ActorKind.BlockedCar or ActorKind.BlockedBus or ActorKind.BlockedFireTruck or ActorKind.BlockedPoliceCar,
                    dx, dy, cellPixels, kind == ActorKind.Aircraft, kind == ActorKind.Ship,
                    kind is ActorKind.FireTruck or ActorKind.BlockedFireTruck,
                    kind is ActorKind.PoliceCar or ActorKind.BlockedPoliceCar);
            using var dc = actor.Visual.RenderOpen(); dc.DrawDrawing(sprite);
        }
        double target = Math.Atan2(dy, dx) * 180 / Math.PI;
        if (!actor.Initialized) { actor.Angle = target; actor.Initialized = true; }
        else { double difference = (target - actor.Angle + 540) % 360 - 180; actor.Angle += difference * Math.Min(1, seconds * 18); }
        double offset = (kind is ActorKind.Person or ActorKind.BlockedPerson ? .24 : .0875) * cellPixels;
        double radians = actor.Angle * Math.PI / 180;
        actor.Translation.X = position.X * cellPixels - Math.Sin(radians) * offset;
        actor.Translation.Y = position.Y * cellPixels + Math.Cos(radians) * offset - (kind == ActorKind.Aircraft ? .72 * cellPixels : 0);
        actor.Depth = actor.Translation.X + actor.Translation.Y;
        actor.Visual.Opacity = 1;
    }
    private void DrawRoute(DrawingVisual visual, IReadOnlyList<RoadCell>? route, Brush brush)
    {
        using var dc = visual.RenderOpen();
        if (route is null || route.Count == 0) return;
        var pen = Pen(brush, .035);
        for (int i = 0; i + 1 < route.Count; i++) dc.DrawLine(pen, Center(route[i]), Center(route[i + 1]));
        dc.DrawEllipse(brush, null, Center(route[0]), .06 * cellPixels, .06 * cellPixels);
        dc.DrawEllipse(brush, null, Center(route[^1]), .06 * cellPixels, .06 * cellPixels);
    }
    private static (int X, int Y) Heading(Journey? trip)
    {
        if (trip is null || trip.Route.Count < 2) return (1, 0);
        int index = Math.Min(trip.SegmentIndex, trip.Route.Count - 2);
        var a = trip.Route[index]; var b = trip.Route[index + 1]; return (b.X - a.X, b.Y - a.Y);
    }
    private Point Point(MapPosition position) => new(position.X * cellPixels, position.Y * cellPixels);
    private Point Center(RoadCell cell) => new((cell.X + .5) * cellPixels, (cell.Y + .5) * cellPixels);
    private Pen Pen(Brush brush, double width) { var pen = new Pen(brush, width * cellPixels); pen.Freeze(); return pen; }
    private enum ActorKind { None, Person, BlockedPerson, Car, BlockedCar, Bus, BlockedBus, FireTruck, BlockedFireTruck, PoliceCar, BlockedPoliceCar, Aircraft, Ship }
    private class SceneItem
    {
        public DrawingVisual Visual { get; } = new();
        public TranslateTransform Translation { get; } = new();
        public double Depth { get; set; }
        public long Order { get; set; }
        public RoadCell? Cell { get; init; }
        public Point Position => new(Translation.X, Translation.Y);
        public SceneItem()
        {
            var group = new TransformGroup(); group.Children.Add(new MatrixTransform(IsometricProjection.UprightMatrix)); group.Children.Add(Translation);
            Visual.Transform = group;
        }
    }
    private sealed class ActorVisual : SceneItem
    {
        public Guid Id { get; init; }
        public ActorKind Kind { get; set; }
        public int Dx { get; set; }
        public int Dy { get; set; }
        public int Generation { get; set; }
        public bool Initialized { get; set; }
        public double Angle { get; set; }
    }
    private sealed class DepthComparer : IComparer<SceneItem>
    {
        public static readonly DepthComparer Instance = new();
        public int Compare(SceneItem? a, SceneItem? b) { int result = a!.Depth.CompareTo(b!.Depth); return result != 0 ? result : a.Order.CompareTo(b.Order); }
    }
}
