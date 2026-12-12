using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Globalization;
using CityFoundation.ViewModels;
using Library.Incidents;
using Library.Models;
using Library.Population;
using Library.Transport;

namespace CityFoundation.Rendering;

public partial class WorldMapRenderer
{
    private IncidentOverlay incidentOverlay = null!;
    private IncidentGroundLayer? incidentGround;
    private Action<IReadOnlyList<RoadCell>>? incidentBrush;
    private Action<Point>? incidentPicker;
    private readonly List<RoadCell> incidentRoute = new();
    private IReadOnlyList<RoadCell> incidentCandidates = Array.Empty<RoadCell>();
    private RoadCell? incidentHover;
    private bool incidentStroke, pickIncidentVehicle, pickIncidentTree;
    private bool incidentMouseDown;
    private int incidentDiameter, incidentRadius;
    private (int Tornadoes, int Trees, int Breakdowns, int Dumps, long City) drawnIncidents;
    private IReadOnlyDictionary<Guid, string> vehicleLabels = new Dictionary<Guid, string>();
    private Guid? selectedIncidentVehicle, followedIncidentVehicle;
    private (MapPosition Position, double Zoom, double Width, double Height, Thickness Insets)? lastVehicleView;
    private static readonly Lazy<Drawing[]> FallenTreeSprites = new(() =>
        Enumerable.Range(0, 3).Select(type => StylizedArt.Tree(type, 1)).ToArray());
    public event Action<Guid>? IncidentSelected;
    internal event Action<TornadoTree>? TornadoTreeSelected;
    internal event Action<RoadCell>? TornadoGroundSelected;

    // Обновляет подписи машин, доступных для выбора в режиме поломок.
    internal void SetIncidentVehicleLabels(IReadOnlyDictionary<Guid, string> labels)
    {
        vehicleLabels = labels;
        RefreshIncidentVisuals();
    }

    // Переводит камеру к выбранной машине и при запросе включает слежение за ней.
    internal void SelectIncidentVehicle(Guid? id, bool follow)
    {
        selectedIncidentVehicle = id;
        followedIncidentVehicle = follow ? id : null;
        lastVehicleView = null;
        if (id is { } vehicleId && currentWorld?.City.Vehicles.Find(vehicle => vehicle.Id == vehicleId) is { } selected)
            FocusPosition(selected.Position, Math.Max(12, scale.ScaleX));
        else RefreshIncidentVisuals();
    }

    // Отключает слежение камеры за машиной.
    internal void StopIncidentVehicleFollow()
    {
        followedIncidentVehicle = null;
        lastVehicleView = null;
    }

    // Сбрасывает выбор машины, подписи и слежение при выходе из режима поломок.
    internal void ClearIncidentVehicleSelection()
    {
        StopIncidentVehicleFollow();
        selectedIncidentVehicle = null;
        SetIncidentVehicleLabels(new Dictionary<Guid, string>());
    }

    // Ищет в текущем городе машину, за которой следит камера.
    private Vehicle? FollowedIncidentVehicle() => followedIncidentVehicle is { } id
        ? currentWorld?.City.Vehicles.Find(vehicle => vehicle.Id == id) : null;

    // Обновляет положение камеры, когда машина или параметры обзора изменились.
    private void RefreshVehicleFollow()
    {
        if (FollowedIncidentVehicle() is not { } vehicle) return;
        var view = (vehicle.Position, scale.ScaleX, viewport.ActualWidth, viewport.ActualHeight, ViewportInsets);
        if (lastVehicleView == view) return;
        lastVehicleView = view;
        FocusPosition(vehicle.Position, view.Item2);
    }

    // Добавляет поверх карты отдельный слой для значков и подсказок инцидентов.
    private void AddIncidentOverlay()
    {
        incidentOverlay = new IncidentOverlay(this) { IsHitTestVisible = false };
        incidentOverlay.SetBinding(FrameworkElement.WidthProperty, new System.Windows.Data.Binding(nameof(FrameworkElement.ActualWidth)) { Source = viewport });
        incidentOverlay.SetBinding(FrameworkElement.HeightProperty, new System.Windows.Data.Binding(nameof(FrameworkElement.ActualHeight)) { Source = viewport });
        Panel.SetZIndex(incidentOverlay, 70);
        viewport.Children.Add(incidentOverlay);
    }

    // Включает инструмент рисования маршрута торнадо с заданным диаметром.
    public void SetIncidentBrush(int diameter, Action<IReadOnlyList<RoadCell>> onDrawn)
    {
        ClearPaintBrush();
        incidentBrush = onDrawn;
        incidentDiameter = diameter;
        Mouse.OverrideCursor = Cursors.Cross;
    }

    // Включает выбор клетки и передаёт её вызывающему инструменту, например при установке свалки.
    public void SetIncidentCellPicker(int radius, Action<RoadCell> onPicked, IReadOnlyList<RoadCell>? candidates = null)
    {
        ClearPaintBrush();
        incidentRadius = radius;
        incidentCandidates = candidates ?? Array.Empty<RoadCell>();
        incidentPicker = screen =>
        {
            if (PickConstructionCell(screen) is { } cell) onPicked(cell);
            else Feedback(NotificationLevel.Information, "Инциденты", "Выберите клетку внутри карты.");
        };
        Mouse.OverrideCursor = Cursors.Cross;
        RefreshIncidentVisuals();
    }

    // Включает выбор посаженного дерева рядом с дорогой, которую можно перекрыть.
    public void SetIncidentTreePicker(Action<Guid> onPicked)
    {
        ClearPaintBrush();
        pickIncidentTree = true;
        incidentPicker = screen =>
        {
            var nearest = AdjacentTrees()
                .Select(tree => (Tree: tree, Distance: (ProjectIncident(MapPosition.Center(new(tree.X, tree.Y))) - screen).LengthSquared))
                .Where(item => item.Distance <= 18 * 18).OrderBy(item => item.Distance).FirstOrDefault();
            if (nearest.Tree != null) onPicked(nearest.Tree.Id);
            else Feedback(NotificationLevel.Information, "Упавшее дерево", "Выберите подсвеченное посаженное дерево рядом с дорогой.");
        };
        Mouse.OverrideCursor = Cursors.Cross;
        RefreshIncidentVisuals();
    }

    // Включает выбор машины по её модели или подписи и учитывает припаркованные машины.
    public void SetIncidentVehiclePicker(Action<Guid> onPicked)
    {
        ClearPaintBrush();
        pickIncidentVehicle = true;
        incidentPicker = screen =>
        {
            if (currentWorld is not { } world) return;
            Guid? picked = incidentOverlay.PickVehicleLabel(screen) ?? PickVehicle(screen);
            if (picked is { } target && !world.City.Vehicles.Any(vehicle =>
                vehicle.Id == target && IncidentService.CanBreakVehicle(vehicle)))
            {
                Feedback(NotificationLevel.Information, "Поломка машины", "Поломка доступна только для автомобилей и автобусов.");
                return;
            }
            if (picked == null)
                picked = world.City.Vehicles
                    .Where(vehicle => IncidentService.CanBreakVehicle(vehicle) && !vehicle.IsOnRoad && vehicle.Kind != VehicleKind.Bus)
                    .Select(vehicle => (vehicle.Id, Broken: world.City.Incidents.IsBroken(vehicle.Id),
                        Distance: (ProjectIncident(vehicle.Position) - screen).LengthSquared))
                    .Where(item => item.Distance <= 12 * 12)
                    .OrderBy(item => item.Distance).ThenBy(item => item.Broken).Select(item => (Guid?)item.Id).FirstOrDefault();
            if (picked is { } id) onPicked(id);
            else Feedback(NotificationLevel.Information, "Поломка машины", "Щёлкните по машине или подписи над ней.");
        };
        Mouse.OverrideCursor = Cursors.Cross;
        RefreshIncidentVisuals();
    }

    // Отменяет инструмент, убирает его подсказки и освобождает захваченную мышь.
    public void ClearIncidentTool()
    {
        bool active = incidentPicker != null || incidentBrush != null || incidentRoute.Count != 0;
        bool captured = incidentStroke;
        incidentStroke = pickIncidentVehicle = pickIncidentTree = false;
        incidentPicker = null; incidentBrush = null; incidentHover = null;
        incidentRadius = 0;
        incidentRoute.Clear();
        incidentCandidates = Array.Empty<RoadCell>();
        if (captured) viewport.ReleaseMouseCapture();
        if (!active) return;
        Mouse.OverrideCursor = null;
        RefreshIncidentVisuals();
    }

    // Обрабатывает нажатие мыши для текущего инструмента и начинает мазок кисти при необходимости.
    private bool BeginIncidentInput(Point screen)
    {
        if (incidentPicker != null)
        {
            incidentMouseDown = true;
            incidentPicker(screen);
            return true;
        }
        if (incidentBrush == null) return false;
        incidentMouseDown = true;
        if (PickConstructionCell(screen) is not { } cell) return true;
        incidentRoute.Clear();
        incidentRoute.Add(cell);
        incidentStroke = true;
        viewport.CaptureMouse();
        RefreshIncidentVisuals();
        return true;
    }

    // Добавляет в маршрут новую клетку при движении кисти без повторения предыдущей точки.
    private void ExtendIncidentStroke(Point screen)
    {
        if (incidentRoute.Count >= IncidentService.MaxRoutePoints || PickConstructionCell(screen) is not { } cell ||
            incidentRoute[^1] == cell) return;
        incidentRoute.Add(cell);
        RefreshIncidentVisuals();
    }

    // Завершает мазок и передаёт готовый маршрут в окно торнадо.
    private void EndIncidentStroke()
    {
        if (!incidentStroke) return;
        incidentStroke = false;
        incidentBrush?.Invoke(incidentRoute.ToArray());
    }

    // Обновляет подсветку и предпросмотр при переходе указателя в другую клетку.
    private void UpdateIncidentHover(Point screen)
    {
        var cell = PickConstructionCell(screen);
        if (cell == incidentHover) return;
        incidentHover = cell;
        RefreshIncidentVisuals();
    }

    // Переводит координаты карты в координаты экрана для значков и областей выбора.
    private Point ProjectIncident(MapPosition position) =>
        GroundToView(new(position.X * ConstructionGrid.CellSize * CellPixelSize, position.Y * ConstructionGrid.CellSize * CellPixelSize));

    // Возвращает готовый рисунок дерева нужного типа для завала на дороге.
    private static Drawing FallenTreeSprite(FallenTree tree) =>
        FallenTreeSprites.Value[(int)(tree.Type ?? TreeModelType.Spruce)];

    // Располагает и поворачивает рисунок дерева в сторону перекрытой дороги.
    private Matrix FallenTreeTransform(FallenTree tree)
    {
        var source = MapPosition.Center(tree.Source);
        double dx = tree.Road.X - tree.Source.X, dy = tree.Road.Y - tree.Source.Y;
        var root = new MapPosition(source.X + .20 * dx, source.Y + .20 * dy);
        var projectedRoot = ProjectIncident(root);
        var along = ProjectIncident(new(root.X + 1.15 * dx, root.Y + 1.15 * dy)) - projectedRoot;
        var across = ProjectIncident(new(root.X + dy, root.Y - dx)) - projectedRoot;
        return new(across.X, across.Y, -along.X, -along.Y, projectedRoot.X, projectedRoot.Y);
    }

    // Выбирает модель машины под указателем в текущем режиме карты.
    private Guid? PickVehicle(Point screen) =>
        meshScene != null ? meshScene.PickVehicle(screen) : cityLayer?.PickVehicle(ViewToGround(screen));

    // Находит по щелчку инцидент, поваленное дерево или след и передаёт выбор в окно.
    internal bool TrySelectIncident(Point screen)
    {
        if (IncidentSelected == null || currentWorld is not { } world) return false;
        var state = world.City.Incidents;
        var id = PickIncidentMarker(world, screen);
        if (id == null && state.Breakdowns.Count != 0 && PickVehicle(screen) is { } vehicleId)
            id = state.Breakdowns.Find(item => item.VehicleId == vehicleId)?.Id;

        if (id == null)
            for (int i = state.Tornadoes.Count - 1; i >= 0; i--)
            {
                var tornado = state.Tornadoes[i];
                var offset = screen - ProjectIncident(tornado.Position);
                double size = TornadoSize(tornado);
                if (Math.Abs(offset.X) > size * .75 + 5 || offset.Y < -size * 1.1 - 5 || offset.Y > 7) continue;
                id = tornado.Id;
                break;
            }

        id ??= PickFallenTree(world, screen);
        if (id is { } selected)
        {
            IncidentSelected.Invoke(selected);
            return true;
        }
        var ground = ViewToGround(screen);
        var tree = meshScene != null ? meshScene.PickTornadoTree(screen) :
            natureObjectsLayer?.PickTornadoTree(ground) ?? natureLayer?.PickTornadoTree(ground);
        if (tree is { } fallen && TornadoTreeSelected != null)
        {
            TornadoTreeSelected.Invoke(fallen);
            return true;
        }
        if (TornadoGroundSelected != null && state.BareGround.Count != 0 &&
            PickConstructionCell(screen) is { } cell && state.BareGround.Contains(cell) &&
            PickBuildingCell(screen, cycle: false) == null && (meshScene?.IsVisibleTornadoGround(cell) ?? true))
        {
            TornadoGroundSelected.Invoke(cell);
            return true;
        }
        return false;
    }

    // Ищет ближайший значок свалки или поломки, в который попал щелчок.
    private Guid? PickIncidentMarker(World world, Point screen)
    {
        Guid? id = null;
        double closest = double.PositiveInfinity;
        foreach (var dump in world.City.Incidents.Dumps)
            Consider(dump.Id, MapPosition.Center(dump.Cell), 12, 9);
        foreach (var breakdown in world.City.Incidents.Breakdowns)
            if (world.City.Vehicles.Find(vehicle => vehicle.Id == breakdown.VehicleId) is { } vehicle)
                Consider(breakdown.Id, vehicle.Position, 9, 9);
        return id;

        // Проверяет попадание в область значка и запоминает его, если он ближе остальных.
        void Consider(Guid incidentId, MapPosition position, double radiusX, double radiusY)
        {
            var offset = screen - ProjectIncident(position);
            double x = offset.X / radiusX, y = offset.Y / radiusY;
            if (x * x + y * y > 1 || offset.LengthSquared >= closest) return;
            closest = offset.LengthSquared;
            id = incidentId;
        }
    }

    // Масштабирует значок торнадо и ограничивает его размер для удобства выбора.
    private double TornadoSize(Tornado tornado) => Math.Clamp(tornado.Diameter * scale.ScaleX * .9, 10, 65);

    // Ищет завал на дороге по модели, спрайту или перекрытой клетке.
    private Guid? PickFallenTree(World world, Point screen)
    {
        if (world.City.Incidents.FallenTrees.Count == 0) return null;
        if (meshScene?.PickFallenTree(screen) is { } id) return id;

        if (meshScene == null)
            foreach (var tree in world.City.Incidents.FallenTrees.AsEnumerable().Reverse())
            {
                var transform = FallenTreeTransform(tree);
                if (!transform.HasInverse) continue;
                transform.Invert();
                var bounds = FallenTreeSprite(tree).Bounds;
                bounds.Inflate(.08, .08);
                if (!bounds.Contains(transform.Transform(screen))) continue;
                return tree.Id;
            }

        return PickConstructionCell(screen) is { } cell
            ? world.City.Incidents.FallenTrees.Find(tree => tree.Road == cell)?.Id
            : null;
    }

    // Возвращает стоящие посаженные деревья рядом с дорогой, которую можно перекрыть.
    private IEnumerable<PlacedTree> AdjacentTrees()
    {
        if (currentWorld is not { } world) return Array.Empty<PlacedTree>();
        return world.PlacedTrees.Where(tree => !tree.IsFallen && RoadNetwork.AdjacentCells(new(tree.X, tree.Y))
            .Any(cell => world.RoadNetwork.Roads.ContainsKey(cell) && !world.RoadNetwork.IsClosedToVehicles(cell)));
    }

    // Перерисовывает следы, значки и подсказки инцидентов при изменении карты или инструмента.
    private void RefreshIncidentVisuals(bool force = true)
    {
        if (currentWorld is not { } world) return;
        if (meshScene == null && content.Visibility == Visibility.Visible &&
            (world.City.Incidents.BareGround.Count != 0 || incidentGround != null && content.Children.Contains(incidentGround)))
        {
            if (incidentGround == null || !content.Children.Contains(incidentGround))
            {
                incidentGround = new IncidentGroundLayer(world) { IsHitTestVisible = false, Width = content.Width, Height = content.Height };
                Panel.SetZIndex(incidentGround, 20);
                content.Children.Add(incidentGround);
            }
            if (incidentGround.Refresh()) natureObjectsLayer?.Refresh();
        }
        var state = world.City.Incidents;
        var current = (state.Tornadoes.Count, state.FallenTrees.Count, state.Breakdowns.Count, state.Dumps.Count, world.City.Revision);
        if (!force && current == drawnIncidents && state.Tornadoes.Count == 0 && vehicleLabels.Count == 0) return;
        drawnIncidents = current;
        bool needed = state.Tornadoes.Count + state.Dumps.Count + state.FallenTrees.Count + state.Breakdowns.Count != 0 ||
            incidentRoute.Count != 0 || incidentCandidates.Count != 0 || incidentHover != null ||
            pickIncidentVehicle || pickIncidentTree || vehicleLabels.Count != 0;
        if (needed || incidentOverlay.HasDrawing) incidentOverlay.InvalidateVisual();
    }

    private sealed class IncidentGroundLayer(World world) : FrameworkElement
    {
        private int count = -1;
        private long revision = -1;
        // Запрашивает перерисовку слоя следов, когда изменились их количество или состояние.
        internal bool Refresh()
        {
            int current = world.City.Incidents.BareGround.Count;
            if (count == current && revision == world.City.Incidents.GroundRevision) return false;
            count = current;
            revision = world.City.Incidents.GroundRevision;
            InvalidateVisual();
            return true;
        }

        // Рисует голую землю в каждой отмеченной клетке плоской карты.
        protected override void OnRender(DrawingContext dc)
        {
            const double pixels = ConstructionGrid.CellSize * CellPixelSize;
            foreach (var cell in world.City.Incidents.BareGround)
                dc.DrawRectangle(IncidentOverlay.Earth, null, new Rect(cell.X * pixels, cell.Y * pixels, pixels, pixels));
        }
    }

    private sealed class IncidentOverlay(WorldMapRenderer view) : FrameworkElement
    {
        private readonly List<(Guid Id, Rect Bounds)> vehicleTags = new();
        private readonly Dictionary<(string Nickname, bool Selected, double Dpi), FormattedText> vehicleText = new();
        internal static readonly Brush Earth = ColorBrush("#9E7650");
        private static readonly Brush Amber = ColorBrush("#FFCD75");
        private static readonly Brush Gray = ColorBrush("#BBC8CD");
        private static readonly Brush Red = ColorBrush("#F86E66");
        private static readonly Brush Waste = ColorBrush("#A6A04D");
        private static readonly Brush Zone = ColorBrush("#3E9F9F37");
        private static readonly Brush Ink = ColorBrush("#D221241E");
        private static readonly Pen Outline = Stroke(Waste, 1.5);
        private static readonly Pen Preview = Stroke(Amber, 2);
        private static readonly Pen Fault = Stroke(Red, 2.5);
        private static readonly Pen Funnel = Stroke(Gray, 1.6);
        private static readonly Pen TagBorder = Stroke(ColorBrush("#526580"), 1);
        private static readonly Pen SelectedTagBorder = Stroke(ColorBrush("#8BB8F4"), 1.5);
        private static readonly Brush TagText = ColorBrush("#F3F7FF");
        private static readonly Typeface TagTypeface = new("Segoe UI");
        internal bool HasDrawing { get; private set; }
        // Очищает подписи и временные данные слоя при смене карты.
        internal void Reset() { HasDrawing = false; vehicleTags.Clear(); vehicleText.Clear(); InvalidateVisual(); }

        // Узнаёт по координатам щелчка, на какую подпись машины нажали.
        internal Guid? PickVehicleLabel(Point screen)
        {
            if (view.vehicleLabels.Count == 0) return null;
            for (int i = vehicleTags.Count - 1; i >= 0; i--)
                if (view.vehicleLabels.ContainsKey(vehicleTags[i].Id) && vehicleTags[i].Bounds.Contains(screen))
                    return vehicleTags[i].Id;
            return null;
        }

        // Рисует активные инциденты и подсказки выбранного инструмента поверх карты.
        protected override void OnRender(DrawingContext dc)
        {
            if (view.currentWorld is not { } world) return;
            var state = world.City.Incidents;
            foreach (var dump in state.Dumps)
            {
                var center = MapPosition.Center(dump.Cell);
                Circle(dc, center, dump.Radius, Zone, Outline);
                var p = view.ProjectIncident(center);
                dc.DrawEllipse(Ink, Outline, p, 10, 7);
                dc.DrawEllipse(Waste, null, p + new Vector(-3, -3), 3.5, 3.5);
                dc.DrawEllipse(Waste, null, p + new Vector(4, -1), 3, 3.5);
            }
            if (view.meshScene == null)
                foreach (var tree in state.FallenTrees)
                {
                    dc.PushTransform(new MatrixTransform(view.FallenTreeTransform(tree)));
                    dc.DrawDrawing(FallenTreeSprite(tree));
                    dc.Pop();
                }
            foreach (var vehicle in world.City.Vehicles)
            {
                bool broken = state.IsBroken(vehicle.Id);
                if (!broken && (!view.pickIncidentVehicle || !IncidentService.CanBreakVehicle(vehicle) ||
                    vehicle.IsOnRoad || vehicle.Kind == VehicleKind.Bus)) continue;
                var p = view.ProjectIncident(vehicle.Position);
                dc.DrawEllipse(Ink, broken ? Fault : Preview, p, 6, 6);
                if (broken)
                {
                    dc.DrawLine(Fault, p + new Vector(-3, -3), p + new Vector(3, 3));
                    dc.DrawLine(Fault, p + new Vector(3, -3), p + new Vector(-3, 3));
                }
            }
            foreach (var item in state.Tornadoes)
            {
                Circle(dc, item.Position, item.Diameter / 2.0, null, Funnel);
                var p = view.ProjectIncident(item.Position);
                double size = view.TornadoSize(item);
                var points = Enumerable.Range(0, 60).Select(i =>
                {
                    double t = i / 59.0, wave = t * Math.PI * 8 + item.Position.X * 2;
                    return p + new Vector(Math.Cos(wave) * size * (.13 + t * .6), -size * t + Math.Sin(wave) * size * .1 * t);
                });
                DrawShape(dc, points, false, null, Funnel);
            }

            if (view.incidentRoute.Count > 0)
            {
                DrawShape(dc, view.incidentRoute.Select(cell => view.ProjectIncident(MapPosition.Center(cell))), false, null, Preview);
                Circle(dc, MapPosition.Center(view.incidentRoute[^1]), view.incidentDiameter / 2.0, null, Preview);
            }
            if (view.incidentHover is { } hover && view.incidentRadius > 0)
                Circle(dc, MapPosition.Center(hover), view.incidentRadius, Zone, Preview);
            foreach (var cell in view.incidentCandidates)
                Circle(dc, MapPosition.Center(cell), .48, Zone, Preview);
            if (view.pickIncidentTree)
                foreach (var tree in view.AdjacentTrees())
                    dc.DrawEllipse(null, Preview, view.ProjectIncident(MapPosition.Center(new(tree.X, tree.Y))), 9, 5);
            DrawVehicleLabels(dc, world);
            HasDrawing = state.Tornadoes.Count + state.FallenTrees.Count + state.Dumps.Count + state.Breakdowns.Count != 0 ||
                view.incidentRoute.Count != 0 || view.incidentHover != null || view.incidentCandidates.Count != 0 ||
                view.pickIncidentTree || view.pickIncidentVehicle || vehicleTags.Count != 0;
        }

        // Располагает подписи над машинами и запоминает области, по которым можно нажать.
        private void DrawVehicleLabels(DrawingContext dc, World world)
        {
            vehicleTags.Clear();
            if (view.vehicleLabels.Count == 0) { vehicleText.Clear(); return; }
            if (vehicleText.Count > view.vehicleLabels.Count * 2 + 32) vehicleText.Clear();
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var screen = new Rect(RenderSize);
            foreach (var vehicle in world.City.Vehicles.OrderByDescending(item => item.Id == view.selectedIncidentVehicle))
            {
                if (!view.vehicleLabels.TryGetValue(vehicle.Id, out var nickname) || world.City.Incidents.IsBroken(vehicle.Id)) continue;
                var anchor = view.ProjectIncident(vehicle.Position);
                if (!screen.Contains(anchor)) continue;
                bool selected = vehicle.Id == view.selectedIncidentVehicle;
                var key = (nickname, selected, dpi);
                if (!vehicleText.TryGetValue(key, out var text))
                {
                    text = new FormattedText(nickname, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                        TagTypeface, selected ? 13 : 12, TagText, dpi)
                        { MaxTextWidth = 140, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                    vehicleText.Add(key, text);
                }
                double width = text.Width + 12, height = text.Height + 5;
                var bounds = new Rect(Math.Clamp(anchor.X - width / 2, 0, Math.Max(0, screen.Width - width)),
                    anchor.Y - height - 12, width, height);
                for (int offset = 0; offset < 3 && vehicleTags.Any(tag => tag.Bounds.IntersectsWith(bounds)); offset++)
                    bounds.Offset(0, -height - 2);
                if (!screen.Contains(bounds) || vehicleTags.Any(tag => tag.Bounds.IntersectsWith(bounds))) continue;
                var pen = selected ? SelectedTagBorder : TagBorder;
                dc.DrawLine(pen, anchor, new(bounds.Left + bounds.Width / 2, bounds.Bottom));
                dc.DrawRoundedRectangle(Ink, pen, bounds, 4, 4);
                dc.DrawText(text, new(bounds.Left + 6, bounds.Top + 2));
                vehicleTags.Add((vehicle.Id, bounds));
            }
        }

        // Рисует границу зоны по окружности в координатах карты.
        private void Circle(DrawingContext dc, MapPosition center, double radius, Brush? fill, Pen line) =>
            DrawShape(dc, Enumerable.Range(0, 48).Select(i =>
            {
                double angle = i * Math.PI / 24;
                return view.ProjectIncident(new(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle)));
            }), true, fill, line);

        // Соединяет экранные точки в фигуру для маршрута, контура или значка.
        private static void DrawShape(DrawingContext dc, IEnumerable<Point> points, bool closed, Brush? fill, Pen pen)
        {
            using var enumerator = points.GetEnumerator();
            if (!enumerator.MoveNext()) return;
            var shape = new StreamGeometry();
            using (var path = shape.Open())
            {
                path.BeginFigure(enumerator.Current, fill != null, closed);
                while (enumerator.MoveNext()) path.LineTo(enumerator.Current, true, false);
            }
            dc.DrawGeometry(fill, pen, shape);
        }

        // Создаёт кисть из указанного цвета и закрепляет её для повторного использования.
        private static Brush ColorBrush(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        // Создаёт готовое перо заданной толщины для повторной отрисовки контуров.
        private static Pen Stroke(Brush brush, double width)
        {
            var pen = new Pen(brush, width);
            pen.Freeze();
            return pen;
        }
    }
}
