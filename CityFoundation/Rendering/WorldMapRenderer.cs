
using CityFoundation.ViewModels;
using Library.Construction;
using Library.FireService;
using Library.Models;
using Library.PoliceService;
using Library.Population;
using Library.Terrain;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CityFoundation.Rendering;

public partial class WorldMapRenderer : IDisposable
{
    private const double CellPixelSize = 0.5;

    private const double MinZoom = 0.3;
    private const double MaxZoom = 24;
    private const double InitialZoom = 1;


    private readonly Canvas viewport;
    private readonly Canvas content;

    private readonly MatrixTransform projection = new();
    private readonly ScaleTransform scale = new();
    private readonly TranslateTransform translate = new();

    private RoadMapLayer? roadLayer;
    private CityMapLayer? cityLayer;
    private NatureMapLayer? natureLayer;
    private NatureObjectsMapLayer? natureObjectsLayer;
    private TerrainMeshScene? meshScene;
    public bool UseTerrainMesh { get; private set; }
    public TerrainMeshScene? MeshScene => meshScene;
    public Task WaitForTerrainAsync() => meshScene?.WhenIdle ?? Task.CompletedTask;
    public async Task SetTerrainMeshModeAsync(bool enabled)
    { UseTerrainMesh = enabled; if (currentWorld != null) await SetWorldAsync(currentWorld); }
    public void SetResourcesVisible(bool visible)
    {
        meshScene?.SetResourcesVisible(visible);
    }
    public bool FocusHill()
    { if (meshScene == null) return false; meshScene.FocusHill(ViewportInsets); return true; }
    private Action<RoadCell>? mapAction;
    private Action<RoadCell, RoadCell>? mapLineAction;

    private RoadCell? lineStart;
    private RoadCell? lineEnd;

    private bool isSelectingMapLine;
    public bool GroundPlacement { get; private set; }
    public RoadCell? PickMapActionCell(Point screen) => GroundPlacement ? PickConstructionCell(screen)
        : PickBuildingCell(screen) ?? PickConstructionCell(screen);
    private Point dragStart;
    private bool hasDragged;
    public event Action<Guid>? ResidentSelected;
    public event Action<Guid>? BuildingSelected;
    private readonly BuildingSelectionCycle buildingCycle = new();
    private RoadCell? PickBuildingCell(Point screen) => PickBuildingCell(screen, Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));

    private RoadCell? PickBuildingCell(Point screen, bool cycle)
    {
        if (cycle)
            return buildingCycle.Next(screen, meshScene?.PickBuildings(screen) ?? cityLayer?.PickBuildings(ViewToGround(screen)) ?? Array.Empty<RoadCell>());
        buildingCycle.Reset();
        return meshScene?.PickBuilding(screen) ?? cityLayer?.PickBuilding(ViewToGround(screen));
    }

    public bool TrySelectBuildingCard(Point screen, bool cycle = false) => TrySelectBuildingCard(screen, cycle, out _);

    private bool TrySelectBuildingCard(Point screen, bool cycle, out CityBuilding? building)
    {
        building = null;
        if (currentWorld == null || mapAction != null || isToolActive) return false;
        var cell = PickBuildingCell(screen, cycle);
        if (!cycle) cell ??= PickConstructionCell(screen);
        var candidate = currentWorld.City.Buildings.FirstOrDefault(b => b.Cell == cell);
        building = candidate;
        if (candidate == null || candidate.Kind is not (BuildingKind.Home or BuildingKind.Airport or BuildingKind.Seaport or
                BuildingKind.MedicalClinic or BuildingKind.MedicalHospital or BuildingKind.School or BuildingKind.College or BuildingKind.University) &&
            !currentWorld.City.Textile.Factories.Any(f => f.BuildingId == candidate.Id) &&
            !currentWorld.City.Industry.Processors.Any(p => p.BuildingId == candidate.Id) &&
            !currentWorld.City.Industry.PowerPlants.Any(p => p.BuildingId == candidate.Id) &&
            !currentWorld.City.Healthcare.Facilities.Any(f => f.BuildingId == candidate.Id) &&
            !currentWorld.City.Woodworking.Any(complex => complex.BuildingId == candidate.Id) &&
            FireStationService.Find(currentWorld, candidate.Id) == null &&
            PoliceFacilityService.Find(currentWorld, candidate.Id) == null)
            return false;
        BuildingSelected?.Invoke(candidate.Id);
        return true;
    }
    public event Action<NotificationLevel, string, string>? FeedbackRequested;
    private bool endpointOutside;
    private bool ctrlPanning;
    private string MapActionTitle => isErasing ? "Снос дороги" : "Строительство дороги";
    private void Feedback(NotificationLevel level, string title, string reason) => FeedbackRequested?.Invoke(level, title, reason);
    public Thickness ViewportInsets { get; set; }

    private World? currentWorld;
    private CancellationTokenSource? renderCancellation;
    private int renderVersion;
    private ResourceLayer visibleResourceLayers = ResourceLayer.All;
    public bool ShowGrid { get; set; } = true;
    public void RefreshGridVisibility() => UpdateLod();

    private bool isDragging;
    private Point lastMousePosition;

    private RoadConstructionService? construction;
    private RoadEditSession? roadEdit;
    private RoadCell? strokeStart;
    private RoadCell? lastPreviewCell;
    // Режим строительства дорог ЛКМ
    private bool isPainting;
    private bool isErasing;
    private RoadType selectedRoadType = RoadType.Dirt;
    private RoadDirection selectedRoadDirection = RoadDirection.TwoWay;

    //коллекция чтобы не пытаться закрасить уже закрашенный пиксель повторно
    private readonly Dictionary<RoadSpriteKey, BitmapSource> roadSprites = new();
    private readonly record struct RoadSpriteKey(RoadType Type, RoadDirection Direction, RoadAxis Axis, int Connections, int Dx, int Dy, bool Mixed);


    private bool isToolActive;

    public bool IsToolActive
    {
        get => isToolActive;
        set
        {
            isToolActive = value;
            if (!value) StopPainting();
        }
    }
    //режим стирания дороги
    public void SetEraseMode(int size = 1)
    {
        isToolActive = true;
        isErasing = true;
        UpdateLod();
    }
    //выбирается размер кисти и режим рисования
    public void SetPaintBrush(Color color, int size, double opacity = 0.85)
    {
        selectedRoadType = size >= 15 ? RoadType.Highway : size >= 10 ? RoadType.Ordinary : RoadType.Dirt;
        selectedRoadDirection = RoadDirection.TwoWay;
        isToolActive = true;
        isErasing = false;
        UpdateLod();
    }

    public void SetRoadTool(RoadType type, RoadDirection direction)
    {
        selectedRoadType = type;
        selectedRoadDirection = direction;
        isToolActive = true;
        isErasing = false;
        UpdateLod();
    }

    //отключает активные элементы
    public void ClearPaintBrush()
    {
        ClearIncidentTool();
        mapAction = null;
        mapLineAction = null;
        lineStart = null;
        lineEnd = null;
        isSelectingMapLine = false;
        GroundPlacement = false;
        roadLayer?.SetHover(null, ConstructionGrid.CellSize * CellPixelSize);
        meshScene?.SetHover(null, false);
        isToolActive = false;
        isErasing = false;
        bool cancelPreview = roadEdit != null;
        roadEdit?.Cancel();
        roadEdit = null;
        StopPainting();
        if (cancelPreview) { RedrawRoads(); Feedback(NotificationLevel.Information, "Действие отменено", "Предпросмотр дороги отменён. Изменения этого движения мыши не сохранены."); }
        Mouse.OverrideCursor = null;
        UpdateLod();
    }
    public void SetMapLineTool(Action<RoadCell, RoadCell> action)
    {
        ClearPaintBrush();

        mapLineAction = action;
        Mouse.OverrideCursor = Cursors.Cross;

        UpdateLod();
    }

    public void SetMapTool(Action<RoadCell> action, bool groundPlacement = false)
    { ClearPaintBrush(); mapAction = action; GroundPlacement = groundPlacement; Mouse.OverrideCursor = Cursors.Cross; UpdateLod(); }

    public void RefreshCity(Guid? selected, IReadOnlyList<RoadCell>? route)
    {
        RefreshVehicleFollow();
        bool showParkedVehicles = vehicleLabels.Count != 0;
        if (meshScene != null)
        {
            meshScene.ShowParkedVehicles = showParkedVehicles;
            meshScene.RefreshCity(selected, route);
        }
        else
        {
            if (cityLayer != null)
            {
                cityLayer.ShowParkedVehicles = showParkedVehicles;
                cityLayer.Refresh(selected, route);
            }
            natureLayer?.RefreshObstacles();
            natureObjectsLayer?.RefreshFallenTrees();
        }
        RefreshIncidentVisuals(force: false);
    }
    public void RefreshNatureObjects()
    {
        if (meshScene != null)
        {
            meshScene.RefreshNatureObjects();
        }
        else
        {
            natureObjectsLayer?.Refresh();
        }
    }

    public void FocusPosition(MapPosition position, double zoom = 12)
    {
        if (meshScene != null) { meshScene.Focus(position, zoom, ViewportInsets); scale.ScaleX = scale.ScaleY = meshScene.Zoom; UpdateLod(); return; }
        scale.ScaleX = scale.ScaleY = Math.Clamp(zoom, MinZoom, MaxZoom);
        var point = projection.Transform(new Point(position.X * ConstructionGrid.CellSize * CellPixelSize, position.Y * ConstructionGrid.CellSize * CellPixelSize));
        translate.X = (ViewportInsets.Left + viewport.ActualWidth - ViewportInsets.Right) / 2 - point.X * scale.ScaleX;
        translate.Y = (ViewportInsets.Top + viewport.ActualHeight - ViewportInsets.Bottom) / 2 - point.Y * scale.ScaleY;
        ClampTranslation(); UpdateLod();
    }

    public void FocusCity()
    {
        if (meshScene != null) { meshScene.FocusCity(ViewportInsets); scale.ScaleX = scale.ScaleY = meshScene.Zoom; UpdateLod(); return; }
        if (currentWorld?.City.Buildings.Count is null or 0) return;
        var buildings = currentWorld.City.Buildings;
        double minX = buildings.Min(b => b.Cell.X), maxX = buildings.Max(b => b.Cell.X);
        double minY = buildings.Min(b => b.Cell.Y), maxY = buildings.Max(b => b.Cell.Y);
        double pixels = ConstructionGrid.CellSize * CellPixelSize;
        var corners = new[] { projection.Transform(new Point(minX * pixels, minY * pixels)),
            projection.Transform(new Point(maxX * pixels, minY * pixels)), projection.Transform(new Point(minX * pixels, maxY * pixels)),
            projection.Transform(new Point(maxX * pixels, maxY * pixels)) };
        double spanX = corners.Max(p => p.X) - corners.Min(p => p.X) + 10 * pixels;
        double spanY = corners.Max(p => p.Y) - corners.Min(p => p.Y) + 10 * pixels;
        double zoom = Math.Min(Math.Max(100, viewport.ActualWidth - ViewportInsets.Left - ViewportInsets.Right) * .9 / spanX,
            Math.Max(100, viewport.ActualHeight - ViewportInsets.Top - ViewportInsets.Bottom) * .9 / spanY);
        FocusPosition(new((minX + maxX + 1) / 2, (minY + maxY + 1) / 2), zoom);
    }


    public void ClearPainted()
    {
        if (roadLayer != null) content.Children.Remove(roadLayer);
        roadLayer = null;
    }

    public WorldMapRenderer(Canvas viewport, Canvas content, bool useTerrainMesh = true)
    {
        UseTerrainMesh = useTerrainMesh;
        this.viewport = viewport;
        this.content = content;

        TransformGroup transform = new();
        transform.Children.Add(projection);
        transform.Children.Add(scale);
        transform.Children.Add(translate);

        content.RenderTransform = transform;

        viewport.ClipToBounds = true;
        AddIncidentOverlay();

        RenderOptions.SetBitmapScalingMode(
            content,
            BitmapScalingMode.HighQuality);


        viewport.MouseLeftButtonDown += OnMouseDown;
        viewport.MouseLeftButtonUp += OnMouseUp;
        //для работы ПКМ
        viewport.MouseRightButtonDown += OnMouseDown;
        viewport.MouseRightButtonUp += OnMouseUp;

        viewport.MouseMove += OnMouseMove;
        viewport.MouseWheel += OnMouseWheel;
        viewport.SizeChanged += OnViewportSizeChanged;
        viewport.LostMouseCapture += OnLostMouseCapture;
    }

    private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (currentWorld == null) return;
        if (meshScene != null) { meshScene.Resize(); RefreshIncidentVisuals(); return; }
        translate.X += (e.NewSize.Width - e.PreviousSize.Width) / 2;
        translate.Y += (e.NewSize.Height - e.PreviousSize.Height) / 2;
        ClampTranslation();
        RefreshIncidentVisuals();
    }
    private void OnLostMouseCapture(object sender, MouseEventArgs e) { EndIncidentStroke(); StopPainting(); isDragging = false; Mouse.OverrideCursor = null; }

    public void Dispose()
    {
        ClearPaintBrush();
        viewport.Children.Remove(incidentOverlay);
        meshScene?.Dispose(); meshScene = null;
        renderCancellation?.Cancel();
        renderCancellation?.Dispose();
        viewport.MouseLeftButtonDown -= OnMouseDown;
        viewport.MouseLeftButtonUp -= OnMouseUp;
        viewport.MouseRightButtonDown -= OnMouseDown;
        viewport.MouseRightButtonUp -= OnMouseUp;
        viewport.MouseMove -= OnMouseMove;
        viewport.MouseWheel -= OnMouseWheel;
        viewport.SizeChanged -= OnViewportSizeChanged;
        viewport.LostMouseCapture -= OnLostMouseCapture;
    }

    public async Task SetWorldAsync(World world)
    {
        buildingCycle.Reset();
        ClearPaintBrush();
        currentWorld = world;
        incidentOverlay.Reset();
        construction = new RoadConstructionService(world);
        world.RebuildRoadNetwork();

        renderCancellation?.Cancel();
        renderCancellation?.Dispose();
        renderCancellation = new CancellationTokenSource();
        CancellationToken cancellationToken = renderCancellation.Token;
        int version = Interlocked.Increment(ref renderVersion);

        scale.ScaleX = InitialZoom;
        scale.ScaleY = InitialZoom;
        meshScene?.Dispose(); meshScene = null;
        if (UseTerrainMesh)
        {
            content.Visibility = Visibility.Collapsed; content.Children.Clear();
            roadLayer = null; cityLayer = null; natureLayer = null;
            meshScene = new TerrainMeshScene(viewport, world, cancellationToken);
            meshScene.Failed += ex => Feedback(NotificationLevel.Error, "Объёмный рельеф", ActionFailureMessage.FromException(ex));
            await meshScene.InitializeAsync(); await viewport.Dispatcher.InvokeAsync(UpdateLod); return;
        }
        content.Visibility = Visibility.Visible;

        await DrawAsync(world, version, cancellationToken);

        await viewport.Dispatcher.InvokeAsync(
            new Action(CenterMap),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }



    private async Task DrawAsync(World world, int version, CancellationToken cancellationToken)
    {
        int tileCells = WorldTile.ChunkCount * WorldChunk.Size;
        double tileSize = tileCells * CellPixelSize;

        await viewport.Dispatcher.InvokeAsync(() =>
        {
            if (cancellationToken.IsCancellationRequested || version != renderVersion || !ReferenceEquals(currentWorld, world))
                return;

            content.Children.Clear();

            ClearPainted();
            isPainting = false;


            natureLayer = null;
            natureObjectsLayer = null;
            cityLayer = null;

            content.Width = world.TotalCellWidth * CellPixelSize;
            content.Height = world.TotalCellHeight * CellPixelSize;

            projection.Matrix = IsometricProjection.GroundMatrix(content.Height);
            CenterMap();

            roadLayer = null;

            natureLayer = new NatureMapLayer(world, CellPixelSize) { Width = content.Width, Height = content.Height, IsHitTestVisible = false };
            Panel.SetZIndex(natureLayer, 25); content.Children.Add(natureLayer);
            natureObjectsLayer = new NatureObjectsMapLayer(world, ConstructionGrid.CellSize * CellPixelSize)
            {
                Width = content.Width,
                Height = content.Height,
                IsHitTestVisible = false
            };

            Panel.SetZIndex(natureObjectsLayer, 30);
            content.Children.Add(natureObjectsLayer);

            UpdateLod();
            RedrawRoads();
            cityLayer = new CityMapLayer(world, ConstructionGrid.CellSize * CellPixelSize)
            { Width = content.Width, Height = content.Height, IsHitTestVisible = false };
            Panel.SetZIndex(cityLayer, 45);
            content.Children.Add(cityLayer);
        }, System.Windows.Threading.DispatcherPriority.Render, cancellationToken);

        var deposits = new Dictionary<int, ResourceDeposit>();
        foreach (ResourceDeposit deposit in world.ResourceDeposits)
        {
            if (deposit.Type != ResourceType.Water)
                deposits.TryAdd(deposit.Id, deposit);
        }

        var water = world.WaterBodies.Count == 0 ? null : await Task.Run(() => new WaterTopology(world, cancellationToken), cancellationToken);
        ResourceLayer resourceLayers = visibleResourceLayers;
        var tiles = Enumerable.Range(0, world.Width * world.Height)
            .Select(index => world.Tiles[index / world.Height, index % world.Height])
            .OrderBy(tile => Math.Abs(tile.X - (world.Width - 1) / 2.0) +
                             Math.Abs(tile.Y - (world.Height - 1) / 2.0));
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = 2,
            CancellationToken = cancellationToken
        };

        await Parallel.ForEachAsync(tiles, options, async (tile, token) =>
        {
            WriteableBitmap bitmap = CreateTileBitmap(tile, deposits, resourceLayers, token, water);

            await viewport.Dispatcher.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested ||
                    version != renderVersion ||
                    !ReferenceEquals(currentWorld, world))
                    return;

                Image image = new()
                {
                    Source = bitmap,
                    Width = tileSize + 2 * CellPixelSize,
                    Height = tileSize + 2 * CellPixelSize,
                    Stretch = Stretch.Fill,
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = true
                };

                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                // Matching neighbouring pixels overlap, hiding antialiased cracks after projection.
                Canvas.SetLeft(image, tile.X * tileSize - CellPixelSize);
                Canvas.SetTop(image, tile.Y * tileSize - CellPixelSize);
                Panel.SetZIndex(image, 0);
                content.Children.Add(image);
            }, System.Windows.Threading.DispatcherPriority.Background, token);
        });
    }

    // Создание текстуры тайла
    private WriteableBitmap CreateTileBitmap(
        WorldTile tile,
        IReadOnlyDictionary<int, ResourceDeposit> deposits,
        ResourceLayer resourceLayers,
        CancellationToken cancellationToken, WaterTopology? water = null)
    {
        return PainterlyTerrain.CreateTile(currentWorld!, tile, cancellationToken, (color, cell, x, y) =>
            cell.ResourceDepositId != 0 && deposits.TryGetValue(cell.ResourceDepositId, out var deposit)
                ? ApplyResourceDots(color, deposit, resourceLayers, x, y) : color, padding: 1, water: water);
    }


    public async Task SetResourceLayerVisibility(ResourceLayer layer, bool visible)
    {
        visibleResourceLayers = visible ? visibleResourceLayers | layer : visibleResourceLayers & ~layer;
        if (currentWorld != null) await SetWorldAsync(currentWorld);
    }

    private Color ApplyResourceDots(Color baseColor, ResourceDeposit deposit, ResourceLayer resourceLayers, int x, int y)
    {
        ResourceLayer layer = deposit.Type switch
        {
            ResourceType.Water => ResourceLayer.Water,
            ResourceType.Stone => ResourceLayer.Stone,
            ResourceType.Iron => ResourceLayer.Iron,
            ResourceType.Copper => ResourceLayer.Copper,
            ResourceType.Oil => ResourceLayer.Oil,
            ResourceType.Gas => ResourceLayer.Gas,
            _ => ResourceLayer.None
        };
        if ((resourceLayers & layer) == 0)
            return baseColor;
        double dx = x - deposit.CenterX;
        double dy = y - deposit.CenterY;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        double radius = Math.Max(1, deposit.RadiusCells);
        double centerWeight = Math.Clamp(1 - distance / radius, 0, 1);
        int hash = (x * 73856093) ^ (y * 19349663) ^ deposit.ShapeSeed;
        double markerChance = 0.003 + centerWeight * 0.06;
        double randomValue = Math.Abs(hash % 1000) / 1000.0;
        if (randomValue > markerChance)
            return baseColor;
        Color dot = deposit.Type switch
        {
            ResourceType.Stone => Color.FromRgb(115, 115, 115),
            ResourceType.Iron => Color.FromRgb(188, 65, 45),
            ResourceType.Copper => Color.FromRgb(199, 117, 53),
            ResourceType.Oil => Color.FromRgb(30, 30, 30),
            ResourceType.Gas => Color.FromRgb(150, 100, 220),
            ResourceType.Water => Color.FromRgb(30, 130, 220),
            _ => baseColor
        };
        return Blend(baseColor, dot, 0.72);
    }

    private Color Blend(Color first, Color second, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);

        return Color.FromRgb(
            (byte)(first.R + (second.R - first.R) * amount),
            (byte)(first.G + (second.G - first.G) * amount),
            (byte)(first.B + (second.B - first.B) * amount));
    }

    // LOD сеток
    private void UpdateLod()
    {
        RefreshIncidentVisuals();
        bool transparent = GroundPlacement || isToolActive && !isErasing;
        meshScene?.SetBuildingsTransparent(transparent);
        cityLayer?.SetBuildingsTransparent(transparent);
        if (meshScene != null) { meshScene.SetGrid(ShowGrid && meshScene.Zoom >= 3 && (isToolActive || mapAction != null)); return; }
        double zoom = scale.ScaleX;

        roadLayer?.ShowGrid(ShowGrid && zoom >= 3 && (isToolActive || mapAction != null));
        natureLayer?.SetDetail(zoom >= 2.4);
        UpdateNatureView();
    }

    private void CenterMap()
    {
        if (currentWorld == null)
            return;

        translate.X =
            (viewport.ActualWidth -
             IsometricProjection.Extent(content.Width, content.Height).Width * scale.ScaleX) / 2;

        translate.Y =
            (viewport.ActualHeight -
             IsometricProjection.Extent(content.Width, content.Height).Height * scale.ScaleY) / 2;
        UpdateNatureView();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) incidentMouseDown = false;
        // Ctrl временно превращает ЛКМ в панорамирование карты даже в режиме строительства.
        if (e.ChangedButton == MouseButton.Left && IsCtrlPressed())
        {
            ctrlPanning = true;
            isDragging = true;
            isPainting = false;
            lastMousePosition = e.GetPosition(viewport);
            dragStart = lastMousePosition; hasDragged = false;
            viewport.CaptureMouse();
            Mouse.OverrideCursor = Cursors.SizeAll;
            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButton.Left && BeginIncidentInput(e.GetPosition(viewport)))
        {
            e.Handled = true;
            return;
        }

        if (mapLineAction != null && e.ChangedButton == MouseButton.Left)
        {
            var cell = PickConstructionCell(e.GetPosition(viewport));

            if (cell == null)
            {
                Feedback(
                    NotificationLevel.Error,
                    "Велодорожка",
                    "Выберите клетку внутри карты.");
                e.Handled = true;
                return;
            }

            lineStart = cell;
            lineEnd = cell;
            isSelectingMapLine = true;

            viewport.CaptureMouse();
            Mouse.OverrideCursor = Cursors.Cross;

            e.Handled = true;
            return;
        }

        if (mapAction != null && e.ChangedButton == MouseButton.Left)
        {
            var screenPosition = e.GetPosition(viewport);
            if (PickMapActionCell(screenPosition) is { } cell) mapAction(cell);
            else Feedback(NotificationLevel.Error, "Действие на карте", meshScene?.IsUpdating == true
                ? "Участок рельефа ещё готовится после изменения камеры. Подождите завершения отрисовки."
                : "Клик находится за пределами карты. Выберите клетку внутри мира.");
            e.Handled = true;
            return;
        }

        if (isToolActive && e.ChangedButton == MouseButton.Left)
        {
            if (construction == null || ScreenToCell(e.GetPosition(viewport)) is null)
            {
                Feedback(NotificationLevel.Error, MapActionTitle, meshScene?.IsUpdating == true
                ? "Участок рельефа ещё готовится после изменения камеры. Подождите завершения отрисовки."
                : "Начало участка находится за пределами карты или мир ещё не готов."); e.Handled = true; return;
            }
            isPainting = true;
            endpointOutside = false;



            roadEdit = construction?.BeginEdit();
            strokeStart = ScreenToCell(e.GetPosition(viewport)) is { } raw ? ToRoadCell(raw) : null;
            lastPreviewCell = null;


            viewport.CaptureMouse();
            //меняем курсор на плюсик
            Mouse.OverrideCursor = Cursors.Cross;

            if (isErasing)
                EraseAt(e.GetPosition(viewport));
            else
                PaintAlongSelection(e.GetPosition(viewport));

            e.Handled = true;
            return;
        }

        if (e.ChangedButton != MouseButton.Left)
            return;

        isDragging = true;
        lastMousePosition = e.GetPosition(viewport);
        dragStart = lastMousePosition; hasDragged = false;
        viewport.CaptureMouse();
        Mouse.OverrideCursor = Cursors.Hand;
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && incidentStroke)
        {
            ExtendIncidentStroke(e.GetPosition(viewport));
            EndIncidentStroke();
            viewport.ReleaseMouseCapture();
            incidentMouseDown = false;
            e.Handled = true;
            return;
        }
        if (e.ChangedButton == MouseButton.Left && incidentMouseDown)
        {
            incidentMouseDown = false;
            e.Handled = true;
            return;
        }

        if (isSelectingMapLine && e.ChangedButton == MouseButton.Left)
        {
            isSelectingMapLine = false;

            var start = lineStart;
            var end = PickConstructionCell(e.GetPosition(viewport)) ?? lineEnd;

            lineStart = null;
            lineEnd = null;

            viewport.ReleaseMouseCapture();
            Mouse.OverrideCursor = Cursors.Cross;

            if (start != null && end != null)
            {
                mapLineAction?.Invoke(start.Value, end.Value);
            }

            e.Handled = true;
            return;
        }
        if (isPainting && e.ChangedButton == MouseButton.Left)
        {
            //отмена режима рисования

            StopPainting();
            e.Handled = true;
            return;
        }

        if (e.ChangedButton != MouseButton.Left)
            return;

        isDragging = false;
        viewport.ReleaseMouseCapture();
        Mouse.OverrideCursor = null;
        if (ctrlPanning)
        {
            ctrlPanning = false;
            if (!hasDragged) Feedback(NotificationLevel.Information, "Панорамирование карты", "С зажатым Ctrl левая кнопка перемещает карту. Для строительства отпустите Ctrl и протяните дорогу с зажатой ЛКМ.");
            return;
        }
        if (!hasDragged && mapAction == null && !isToolActive && currentWorld != null)
        {
            var screen = e.GetPosition(viewport);
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                TrySelectBuildingCard(screen, cycle: true);
                return;
            }
            buildingCycle.Reset();
            if (TrySelectIncident(screen)) return;
            var ground = ViewToGround(screen);
            if ((meshScene?.PickResident(screen) ?? cityLayer?.PickResident(ground)) is { } picked) { ResidentSelected?.Invoke(picked); return; }
            double x = ground.X / (ConstructionGrid.CellSize * CellPixelSize);
            double y = ground.Y / (ConstructionGrid.CellSize * CellPixelSize);
            double radius = 8 / (scale.ScaleX * ConstructionGrid.CellSize * CellPixelSize);
            var resident = currentWorld.City.Residents.Where(r => meshScene == null && r.IsAlive)
                .OrderBy(r => Math.Pow(r.Position.X - x, 2) + Math.Pow(r.Position.Y - y, 2))
                .FirstOrDefault(r => Math.Pow(r.Position.X - x, 2) + Math.Pow(r.Position.Y - y, 2) <= radius * radius);
            if (TrySelectBuildingCard(screen, false, out var building)) return;
            resident ??= currentWorld.City.Residents.FirstOrDefault(r => r.IsAlive && building != null && r.CurrentBuildingId == building.Id);
            if (resident != null) ResidentSelected?.Invoke(resident.Id);
            else Feedback(NotificationLevel.Information, "Ничего не выбрано", building != null
                ? $"В здании «{building.Name}» сейчас нет жителей для выбора. Для заселения выберите «Жильё → Заселить семью»."
                : "Здесь нет жителя или здания для выбора. Для строительства сначала выберите инструмент в нижнем меню; дорогу рисуйте с зажатой ЛКМ.");
        }
    }

    private const double MinVisiblePart = 0.85;

    private void ClampTranslation()
    {
        var extent = IsometricProjection.Extent(content.Width, content.Height);
        double mapWidth = extent.Width * scale.ScaleX;
        double mapHeight = extent.Height * scale.ScaleY;

        double viewWidth = viewport.ActualWidth;
        double viewHeight = viewport.ActualHeight;

        double visibleX = Math.Min(viewWidth, mapWidth) * MinVisiblePart;
        double visibleY = Math.Min(viewHeight, mapHeight) * MinVisiblePart;

        double minX = visibleX - mapWidth;
        double maxX = viewWidth - visibleX;

        double minY = visibleY - mapHeight;
        double maxY = viewHeight - visibleY;

        translate.X = Math.Clamp(translate.X, minX, maxX);
        translate.Y = Math.Clamp(translate.Y, minY, maxY);
        UpdateNatureView();
    }

    private void UpdateNatureView()
    {
        if (natureLayer == null || viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) return;
        var corners = new[] { ViewToGround(new(0, 0)), ViewToGround(new(viewport.ActualWidth, 0)),
            ViewToGround(new(0, viewport.ActualHeight)), ViewToGround(new(viewport.ActualWidth, viewport.ActualHeight)) };
        var bounds = new Rect(new Point(corners.Min(p => p.X) - 5, corners.Min(p => p.Y) - 5),
            new Point(corners.Max(p => p.X) + 5, corners.Max(p => p.Y) + 5));
        natureLayer.SetView(bounds);
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (incidentStroke)
        {
            ExtendIncidentStroke(e.GetPosition(viewport));
            return;
        }
        if (incidentRadius > 0) UpdateIncidentHover(e.GetPosition(viewport));

        var hoverCell = isToolActive || mapAction != null || mapLineAction != null
        ? PickConstructionCell(e.GetPosition(viewport))
        : null;
        roadLayer?.SetHover(hoverCell, ConstructionGrid.CellSize * CellPixelSize, hoverCell != null && roadEdit?.LastResult.Failure?.Cell == hoverCell);
        meshScene?.SetHover(hoverCell, hoverCell != null && roadEdit?.LastResult.Failure?.Cell == hoverCell);
        if (isSelectingMapLine)
        {
            lineEnd = hoverCell ?? lineEnd;
            return;
        }
        if (isDragging && IsCtrlPressed())
        {
            Point ctrlPosition = e.GetPosition(viewport);
            Vector ctrlDifference = ctrlPosition - lastMousePosition;
            if ((ctrlPosition - dragStart).Length > 3) hasDragged = true;
            MoveCameraBy(ctrlDifference);
            lastMousePosition = ctrlPosition;
            return;
        }

        if (isPainting)
        {
            Point pos = e.GetPosition(viewport);

            if (isErasing)
                EraseAlongSelection(pos);
            else
                PaintAlongSelection(pos);

            return;
        }

        if (!isDragging)
            return;

        Point position = e.GetPosition(viewport);
        if ((position - dragStart).Length > 3) hasDragged = true;
        Vector difference = position - lastMousePosition;
        MoveCameraBy(difference);
        lastMousePosition = position;
    }

    private void MoveCameraBy(Vector difference)
    {
        if (FollowedIncidentVehicle() != null) return;
        if (meshScene != null) meshScene.Pan(difference);
        else { translate.X += difference.X; translate.Y += difference.Y; ClampTranslation(); }
        RefreshIncidentVisuals();
    }
    private static bool IsCtrlPressed() =>
        Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);
    private void StopPainting()
    {
        if (!isPainting)
            return;

        isPainting = false;
        var result = roadEdit?.Commit();
        roadEdit = null;
        viewport.ReleaseMouseCapture();
        Mouse.OverrideCursor = isToolActive ? Cursors.Cross : null;
        strokeStart = null;
        lastPreviewCell = null;
        if (result?.Failure != null)
            Feedback(result.IsPartial ? NotificationLevel.Warning : result.Failure.Code == RoadFailure.NoChange ? NotificationLevel.Information : NotificationLevel.Error,
                result.IsPartial ? MapActionTitle + ": выполнено частично" : MapActionTitle,
                (result.IsPartial ? $"Изменено клеток: {result.ChangedCells} из {result.RequestedCells}. " : "") + result.Message);
        if (endpointOutside && result?.Failure == null)
            Feedback(result?.HasChanges == true ? NotificationLevel.Warning : NotificationLevel.Error, MapActionTitle,
                "Конец движения вышел за пределы карты. Обработан только последний участок внутри мира.");
        endpointOutside = false;
    }

    //переводит координаты пикселя на экране в индекс клетки мира
    private (int X, int Y)? ScreenToCell(Point screenPoint)
    {
        if (currentWorld == null) return null;

        var ground = ViewToGround(screenPoint);
        if (!double.IsFinite(ground.X) || !double.IsFinite(ground.Y)) return null;
        double contentX = ground.X;
        double contentY = ground.Y;

        int cellX = (int)Math.Floor(contentX / CellPixelSize);
        int cellY = (int)Math.Floor(contentY / CellPixelSize);

        if (cellX < 0 || cellY < 0 ||
            cellX >= currentWorld.TotalCellWidth ||
            cellY >= currentWorld.TotalCellHeight)
            return null;

        return (cellX, cellY);
    }
    public Point GroundToView(Point ground) => meshScene?.GroundToView(ground) ?? content.RenderTransform.Transform(ground);
    public Point ViewToGround(Point screen) => meshScene?.ViewToGround(screen) ?? content.RenderTransform.Inverse?.Transform(screen) ?? screen;
    public RoadCell? PickConstructionCell(Point screen) => ScreenToCell(screen) is { } cell ? ToRoadCell(cell) : null;
    private static RoadCell ToRoadCell((int X, int Y) cell) =>
        new(cell.X / ConstructionGrid.CellSize, cell.Y / ConstructionGrid.CellSize);

    private void PaintAlongSelection(Point screenPoint) => PreviewRoadEdit(screenPoint);
    private void EraseAlongSelection(Point screenPoint) => PreviewRoadEdit(screenPoint);
    private void EraseAt(Point screenPoint) => PreviewRoadEdit(screenPoint);

    private void PreviewRoadEdit(Point screenPoint)
    {
        if (roadEdit == null || strokeStart is not { } start) return;
        endpointOutside = ScreenToCell(screenPoint) is null;
        if (ScreenToCell(screenPoint) is not { } raw) return;
        var end = ToRoadCell(raw);
        if (end == lastPreviewCell) return;
        try { roadEdit.Preview(start, end, selectedRoadType, selectedRoadDirection, isErasing); }
        catch (Exception ex)
        { ClearPaintBrush(); Feedback(NotificationLevel.Error, MapActionTitle, ActionFailureMessage.FromException(ex)); return; }
        lastPreviewCell = end;
        RedrawRoads();
    }
    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        double factor = Math.Pow(1.12, Math.Clamp(e.Delta / 120.0, -10, 10));
        if (FollowedIncidentVehicle() is { } vehicle)
        {
            FocusPosition(vehicle.Position, scale.ScaleX * factor);
            return;
        }
        if (meshScene != null) { meshScene.ZoomAt(e.GetPosition(viewport), factor); scale.ScaleX = scale.ScaleY = meshScene.Zoom; UpdateLod(); return; }

        double newZoom = Math.Clamp(
            scale.ScaleX * factor,
            MinZoom,
            MaxZoom);

        double actualFactor = newZoom / scale.ScaleX;

        Point mouse = e.GetPosition(viewport);

        translate.X =
            mouse.X - (mouse.X - translate.X) * actualFactor;

        translate.Y =
            mouse.Y - (mouse.Y - translate.Y) * actualFactor;

        scale.ScaleX = newZoom;
        scale.ScaleY = newZoom;

        ClampTranslation();
        UpdateLod();
    }

    private void RedrawRoads()
    {
        if (meshScene != null) { meshScene.RefreshRoads(); UpdateLod(); return; }
        if (currentWorld == null) return;
        if (roadLayer == null)
        {
            roadLayer = new RoadMapLayer { Width = content.Width, Height = content.Height, IsHitTestVisible = false };
            Panel.SetZIndex(roadLayer, 35); content.Children.Add(roadLayer);
        }
        var roads = currentWorld.RoadNetwork.Roads;
        var cells = new HashSet<RoadCell>();
        double pixels = ConstructionGrid.CellSize * CellPixelSize;
        var roadDrawing = new DrawingGroup(); var gridDrawing = new DrawingGroup();
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(130, 235, 213, 120)), .08);
        pen.Freeze();
        using (var roadContext = roadDrawing.Open())
        using (var gridContext = gridDrawing.Open())
        {
            foreach (var road in roads.Values)
            {
                roadContext.DrawImage(CreateRoadBitmap(road, roads), new Rect(road.Cell.X * pixels, road.Cell.Y * pixels, pixels, pixels));
                foreach (var cell in RoadNetwork.AdjacentCells(road.Cell))
                    if (!roads.ContainsKey(cell) && cells.Add(cell) && construction?.IsBuildable(cell) == true)
                        gridContext.DrawRectangle(null, pen, new Rect(cell.X * pixels, cell.Y * pixels, pixels, pixels));
            }
        }
        roadDrawing.Freeze(); gridDrawing.Freeze();
        roadLayer.SetDrawings(roadDrawing, gridDrawing);
        natureLayer?.RefreshObstacles();
        UpdateLod();
    }
    private BitmapSource CreateRoadBitmap(Road road, IReadOnlyDictionary<RoadCell, Road> roads)
    {
        const int size = 40;

        Color baseColor = road.Type switch
        {
            RoadType.Dirt => Color.FromRgb(157, 133, 97),
            RoadType.Highway => Color.FromRgb(66, 79, 82),
            _ => Color.FromRgb(89, 100, 97)
        };
        Color edgeColor = road.Type switch
        {
            RoadType.Dirt => Color.FromRgb(184, 144, 91),
            RoadType.Highway => Color.FromRgb(232, 190, 70),
            _ => Color.FromRgb(178, 182, 185)
        };
        var left = currentWorld!.RoadNetwork.IsConnected(road.Cell, new(road.Cell.X - 1, road.Cell.Y));
        var right = currentWorld!.RoadNetwork.IsConnected(road.Cell, new(road.Cell.X + 1, road.Cell.Y));
        var up = currentWorld!.RoadNetwork.IsConnected(road.Cell, new(road.Cell.X, road.Cell.Y - 1));
        var down = currentWorld!.RoadNetwork.IsConnected(road.Cell, new(road.Cell.X, road.Cell.Y + 1));
        bool hasHorizontal = road.Axis is RoadAxis.Horizontal or RoadAxis.Cross || left || right;
        bool hasVertical = road.Axis is RoadAxis.Vertical or RoadAxis.Cross || up || down;
        bool mixedNeighbour = RoadNetwork.AdjacentCells(road.Cell).Any(next => roads.TryGetValue(next, out var other) && other.Type != road.Type);
        int connections = (left ? 1 : 0) | (right ? 2 : 0) | (up ? 4 : 0) | (down ? 8 : 0);
        int headingX = road.OneWayFrom is { } previous ? road.Cell.X - previous.X : 0;
        int headingY = road.OneWayFrom is { } previousY ? road.Cell.Y - previousY.Y : 0;
        var key = new RoadSpriteKey(road.Type, road.Direction, road.Axis, connections, headingX, headingY, mixedNeighbour);
        if (roadSprites.TryGetValue(key, out var cached)) return cached;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                bool center = x is >= 13 and <= 26 && y is >= 13 and <= 26;
                bool horizontal = center || (y is >= 13 and <= 26 && ((left && x < 20) || (right && x >= 20)));
                bool vertical = center || (x is >= 13 and <= 26 && ((up && y < 20) || (down && y >= 20)));
                bool sidewalk = (hasHorizontal && y is 10 or 11 or 28 or 29) &&
                                ((left && x < 20) || (right && x >= 20) || road.Axis == RoadAxis.Horizontal) ||
                                (hasVertical && x is 10 or 11 or 28 or 29) &&
                                ((up && y < 20) || (down && y >= 20) || road.Axis == RoadAxis.Vertical);
                Color c = horizontal || vertical ? baseColor : sidewalk ? Color.FromRgb(205, 178, 118) : Colors.Transparent;
                if ((x * 13 + y * 7) % 31 == 0 && c.A != 0) c = Blend(c, edgeColor, .16);
                if (mixedNeighbour && c.A != 0 && (x == 19 || y == 19)) c = Color.FromRgb(216, 146, 53);
                if (c.A != 0 && road.Direction == RoadDirection.OneWay &&
                    ((hasHorizontal && y == 19) || (hasVertical && x == 19)))
                    c = Color.FromRgb(235, 205, 84); // маркер одностороннего движения
                if (c.A != 0 && road.Direction == RoadDirection.TwoWay &&
                    ((hasHorizontal && y == 19 && x % 9 < 4) || (hasVertical && x == 19 && y % 9 < 4)))
                    c = Color.FromRgb(220, 220, 200); // разделительная разметка двухсторонней дороги
                if (road.Direction == RoadDirection.OneWay && road.OneWayFrom is { } from)
                {
                    int dx = road.Cell.X - from.X, dy = road.Cell.Y - from.Y;
                    int along = (x - 20) * dx + (y - 20) * dy;
                    int across = Math.Abs((x - 20) * dy - (y - 20) * dx);
                    if (along is >= -5 and <= 5 && (across <= 1 || along >= 0 && across <= 5 - along))
                        c = Color.FromRgb(255, 235, 130);
                }
                int i = (y * size + x) * 4; pixels[i] = c.B; pixels[i + 1] = c.G; pixels[i + 2] = c.R; pixels[i + 3] = c.A;
            }
        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        bitmap.Freeze(); roadSprites[key] = bitmap; return bitmap;
    }
}
