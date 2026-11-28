using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Library.Models;
using Library.Population;
using Library.Transport;

namespace CityFoundation.Rendering;

/// <summary>Retained drawings: static geometry is cached, moving actors update only their transforms.</summary>
public sealed class CityMapLayer : FrameworkElement
{
    private readonly World world;
    private readonly double cellPixels;
    private readonly VisualCollection visuals;
    private readonly DrawingVisual buildings = new(), preview = new(), selectedRoute = new(), selection = new();
    private readonly TranslateTransform selectionPosition = new();
    private readonly Dictionary<Guid, ActorVisual> actors = new();
    private IReadOnlyList<RoadCell>? previousPreview, previousSelectedRoute;
    private CityState? previousCity;
    private long buildingRevision = -1, lastTimestamp;
    private int buildingCount = -1, generation;
    private readonly Typeface typeface = new("Segoe UI");
    private static readonly Brush Home = Brush(82, 173, 135), Work = Brush(207, 159, 65), School = Brush(155, 121, 221);
    private static readonly Brush Foot = Brush(247, 215, 108), Car = Brush(90, 179, 255), Bus = Brush(80, 220, 170), Blocked = Brush(255, 90, 90);

    public CityMapLayer(World world, double cellPixels)
    {
        this.world = world; this.cellPixels = cellPixels;
        visuals = new VisualCollection(this) { buildings, preview, selectedRoute, selection };
        selection.Transform = selectionPosition;
        using var dc = selection.RenderOpen();
        dc.DrawEllipse(null, Pen(Brushes.White, .012), new Point(), .11 * cellPixels, .11 * cellPixels);
        selection.Opacity = 0;
    }
    protected override int VisualChildrenCount => visuals.Count;
    protected override Visual GetVisualChild(int index) => visuals[index];

    public void Refresh(Guid? selectedResident, IReadOnlyList<RoadCell>? route)
    {
        long now = Stopwatch.GetTimestamp();
        double seconds = lastTimestamp == 0 ? 1.0 / 60 : Math.Clamp((now - lastTimestamp) / (double)Stopwatch.Frequency, 0, .1);
        lastTimestamp = now;
        if (!ReferenceEquals(previousCity, world.City) || buildingRevision != world.City.Revision || buildingCount != world.City.Buildings.Count)
        {
            previousCity = world.City; buildingRevision = world.City.Revision; buildingCount = world.City.Buildings.Count;
            RebuildBuildings();
        }
        if (!ReferenceEquals(previousPreview, route))
        { previousPreview = route; DrawRoute(preview, route, Brushes.LightGreen); }

        Resident? selectedPerson = null;
        Vehicle? selectedVehicle = null;
        generation++;
        foreach (var person in world.City.Residents)
        {
            if (person.Id == selectedResident) selectedPerson = person;
            if (!person.IsAlive || person.CurrentVehicleId != null ||
                person.Activity is not (ResidentActivity.Walking or ResidentActivity.WaitingForBus or ResidentActivity.Blocked) && person.Id != selectedResident) continue;
            var heading = Heading(person.Journey);
            UpdateActor(person.Id, person.Position, heading.X, heading.Y, person.Activity == ResidentActivity.Blocked ? ActorKind.BlockedPerson : ActorKind.Person, seconds);
        }
        foreach (var vehicle in world.City.Vehicles)
        {
            if (vehicle.Id == selectedPerson?.CurrentVehicleId) selectedVehicle = vehicle;
            if (!vehicle.IsOnRoad && vehicle.Kind != VehicleKind.Bus) continue;
            bool blocked = vehicle.Journey?.Status == JourneyStatus.Blocked;
            UpdateActor(vehicle.Id, vehicle.Position, vehicle.HeadingX, vehicle.HeadingY,
                vehicle.Kind == VehicleKind.Bus ? blocked ? ActorKind.BlockedBus : ActorKind.Bus : blocked ? ActorKind.BlockedCar : ActorKind.Car, seconds);
        }
        foreach (var actor in actors.Values)
            if (actor.Generation != generation && actor.Visual.Opacity != 0) actor.Visual.Opacity = 0;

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
        using var dc = buildings.RenderOpen();
        var outline = Pen(Brushes.Black, .025);
        var entrance = Pen(Brushes.LightGray, .03);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var building in world.City.Buildings)
        {
            var rect = new Rect((building.Cell.X + .12) * cellPixels, (building.Cell.Y + .12) * cellPixels, .76 * cellPixels, .76 * cellPixels);
            dc.DrawRoundedRectangle(building.Kind == BuildingKind.Home ? Home : building.Kind == BuildingKind.Workplace ? Work : School,
                outline, rect, .12 * cellPixels, .12 * cellPixels);
            string letter = building.Kind switch { BuildingKind.Home => "Д", BuildingKind.Workplace => "Р", BuildingKind.School => "Ш", BuildingKind.College => "К", _ => "У" };
            var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, .55 * cellPixels, Brushes.White, dpi);
            dc.DrawText(text, new Point(rect.X + (rect.Width - text.Width) / 2, rect.Y + (rect.Height - text.Height) / 2));
            dc.DrawLine(entrance, Center(building.Cell), Center(building.Entrance));
        }
    }

    private void UpdateActor(Guid id, MapPosition position, int dx, int dy, ActorKind kind, double seconds)
    {
        if (!actors.TryGetValue(id, out var actor))
        {
            actor = new ActorVisual(); actors.Add(id, actor);
            visuals.Insert(visuals.Count - 1, actor.Visual);
        }
        actor.Generation = generation;
        if (actor.Kind != kind)
        {
            actor.Kind = kind;
            using var dc = actor.Visual.RenderOpen();
            bool person = kind is ActorKind.Person or ActorKind.BlockedPerson;
            bool bus = kind is ActorKind.Bus or ActorKind.BlockedBus;
            Brush brush = kind is ActorKind.BlockedPerson or ActorKind.BlockedCar or ActorKind.BlockedBus ? Blocked : person ? Foot : bus ? Bus : Car;
            if (person) dc.DrawEllipse(brush, Pen(Brushes.Black, .008), new Point(), .035 * cellPixels, .035 * cellPixels);
            else
            {
                double length = (bus ? .44 : .27) * cellPixels, width = (bus ? .105 : .085) * cellPixels;
                dc.DrawRoundedRectangle(brush, Pen(Brushes.Black, .012), new Rect(-length / 2, -width / 2, length, width), .02 * cellPixels, .02 * cellPixels);
            }
        }
        if (dx == 0 && dy == 0) dx = 1;
        double target = Math.Atan2(dy, dx) * 180 / Math.PI;
        if (!actor.Initialized) { actor.Angle = target; actor.Initialized = true; }
        else
        {
            double difference = (target - actor.Angle + 540) % 360 - 180;
            actor.Angle += difference * Math.Min(1, seconds * 18);
        }
        bool pedestrian = kind is ActorKind.Person or ActorKind.BlockedPerson;
        double offset = (pedestrian ? .24 : .0875) * cellPixels;
        double radians = actor.Angle * Math.PI / 180;
        actor.Rotation.Angle = actor.Angle;
        actor.Translation.X = position.X * cellPixels - Math.Sin(radians) * offset;
        actor.Translation.Y = position.Y * cellPixels + Math.Cos(radians) * offset;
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
        var a = trip.Route[index]; var b = trip.Route[index + 1];
        return (b.X - a.X, b.Y - a.Y);
    }
    private Point Point(MapPosition position) => new(position.X * cellPixels, position.Y * cellPixels);
    private Point Center(RoadCell cell) => new((cell.X + .5) * cellPixels, (cell.Y + .5) * cellPixels);
    private Pen Pen(Brush brush, double width) { var pen = new Pen(brush, width * cellPixels); pen.Freeze(); return pen; }
    private static SolidColorBrush Brush(byte r, byte g, byte b) { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
    private enum ActorKind { None, Person, BlockedPerson, Car, BlockedCar, Bus, BlockedBus }
    private sealed class ActorVisual
    {
        public DrawingVisual Visual { get; } = new();
        public RotateTransform Rotation { get; } = new();
        public TranslateTransform Translation { get; } = new();
        public ActorKind Kind { get; set; }
        public int Generation { get; set; }
        public bool Initialized { get; set; }
        public double Angle { get; set; }
        public Point Position => new(Translation.X, Translation.Y);
        public ActorVisual()
        { var group = new TransformGroup(); group.Children.Add(Rotation); group.Children.Add(Translation); Visual.Transform = group; }
    }
}
