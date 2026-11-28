
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Threading;
using System.Threading.Tasks;
using Library.Models;
using Library.Construction;
using Library.Population;
using CityFoundation.ViewModels;

namespace CityFoundation.Rendering;

public class WorldMapRenderer : IDisposable
{
    private const double CellPixelSize = 0.5;

    private const double MinZoom = 0.3;
    private const double MaxZoom = 24;
    private const double InitialZoom = 1;

    private const double TileGridZoom = 0.7;

    private readonly Canvas viewport;
    private readonly Canvas content;

    private readonly ScaleTransform scale = new();
    private readonly TranslateTransform translate = new();

    private Rectangle? constructionGrid;
    private RoadMapLayer? roadLayer;
    private Panel? tileGrid;
    private CityMapLayer? cityLayer;
    private Action<RoadCell>? mapAction;
    private Point dragStart;
    private bool hasDragged;
    public event Action<Guid>? ResidentSelected;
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
    }
    //выбирается размер кисти и режим рисования
    public void SetPaintBrush(Color color, int size, double opacity = 0.85)
    {
        selectedRoadType = size >= 15 ? RoadType.Highway : size >= 10 ? RoadType.Ordinary : RoadType.Dirt;
        selectedRoadDirection = RoadDirection.TwoWay;
        isToolActive = true;
        isErasing = false;
    }

    public void SetRoadTool(RoadType type, RoadDirection direction)
    {
        selectedRoadType = type;
        selectedRoadDirection = direction;
        isToolActive = true;
        isErasing = false;
    }

    //отключает активные элементы
    public void ClearPaintBrush()
    {
        mapAction = null;
        isToolActive = false;
        isErasing = false;
        bool cancelPreview = roadEdit != null;
        roadEdit?.Cancel();
        roadEdit = null;
        StopPainting();
        if (cancelPreview) { RedrawRoads(); Feedback(NotificationLevel.Information, "Действие отменено", "Предпросмотр дороги отменён. Изменения этого движения мыши не сохранены."); }
        Mouse.OverrideCursor = null;
    }

    public void SetMapTool(Action<RoadCell> action)
    { ClearPaintBrush(); mapAction = action; Mouse.OverrideCursor = Cursors.Cross; }

    public void RefreshCity(Guid? selected, IReadOnlyList<RoadCell>? route) => cityLayer?.Refresh(selected, route);

    public void FocusPosition(MapPosition position, double zoom = 12)
    {
        scale.ScaleX = scale.ScaleY = Math.Clamp(zoom, MinZoom, MaxZoom);
        translate.X = (ViewportInsets.Left + viewport.ActualWidth - ViewportInsets.Right) / 2 - position.X * ConstructionGrid.CellSize * CellPixelSize * scale.ScaleX;
        translate.Y = (ViewportInsets.Top + viewport.ActualHeight - ViewportInsets.Bottom) / 2 - position.Y * ConstructionGrid.CellSize * CellPixelSize * scale.ScaleY;
        ClampTranslation(); UpdateLod();
    }

    public void FocusCity()
    {
        if (currentWorld?.City.Buildings.Count is null or 0) return;
        var buildings = currentWorld.City.Buildings;
        double minX = buildings.Min(b => b.Cell.X), maxX = buildings.Max(b => b.Cell.X);
        double minY = buildings.Min(b => b.Cell.Y), maxY = buildings.Max(b => b.Cell.Y);
        double pixels = ConstructionGrid.CellSize * CellPixelSize;
        double zoom = Math.Min(Math.Max(100, viewport.ActualWidth - ViewportInsets.Left - ViewportInsets.Right) * .9 / ((maxX - minX + 8) * pixels),
            Math.Max(100, viewport.ActualHeight - ViewportInsets.Top - ViewportInsets.Bottom) * .9 / ((maxY - minY + 8) * pixels));
        FocusPosition(new((minX + maxX + 1) / 2, (minY + maxY + 1) / 2), zoom);
    }

   
    public void ClearPainted()
    {
        if (roadLayer != null) content.Children.Remove(roadLayer);
        roadLayer = null;
    }

    public WorldMapRenderer(Canvas viewport, Canvas content)
    {
        this.viewport = viewport;
        this.content = content;

        TransformGroup transform = new();
        transform.Children.Add(scale);
        transform.Children.Add(translate);

        content.RenderTransform = transform;

        viewport.ClipToBounds = true;

        RenderOptions.SetBitmapScalingMode(
            content,
            BitmapScalingMode.LowQuality);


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

    private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e) { if (currentWorld != null) CenterMap(); }
    private void OnLostMouseCapture(object sender, MouseEventArgs e) { StopPainting(); isDragging = false; Mouse.OverrideCursor = null; }

    public void Dispose()
    {
        ClearPaintBrush();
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
        ClearPaintBrush();
        currentWorld = world;
        construction = new RoadConstructionService(world);
        world.RebuildRoadNetwork();

        renderCancellation?.Cancel();
        renderCancellation?.Dispose();
        renderCancellation = new CancellationTokenSource();
        CancellationToken cancellationToken = renderCancellation.Token;
        int version = Interlocked.Increment(ref renderVersion);

        scale.ScaleX = InitialZoom;
        scale.ScaleY = InitialZoom;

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


            constructionGrid = null;
            tileGrid = null;

            content.Width = world.TotalCellWidth * CellPixelSize;
            content.Height = world.TotalCellHeight * CellPixelSize;

            CenterMap();

            DrawTileGrid(tileSize);
            // Строительная сетка мира скрыта. Отдельная сетка появится только рядом с дорогами.
            constructionGrid = null;
            roadLayer = null;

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
            WriteableBitmap bitmap = CreateTileBitmap(tile, deposits, resourceLayers, token);

            await viewport.Dispatcher.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested ||
                    version != renderVersion ||
                    !ReferenceEquals(currentWorld, world))
                    return;

                Image image = new()
                {
                    Source = bitmap,
                    Width = tileSize,
                    Height = tileSize,
                    Stretch = Stretch.Fill,
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = true
                };

                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.LowQuality);
                Canvas.SetLeft(image, tile.X * tileSize);
                Canvas.SetTop(image, tile.Y * tileSize);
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
        CancellationToken cancellationToken)
    {
        int size = WorldTile.ChunkCount * WorldChunk.Size;

        int stride = size * 3;
        byte[] pixels = new byte[size * stride];

        for (int y = 0; y < size; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int chunkY = y / WorldChunk.Size;
            int cellY = y % WorldChunk.Size;

            for (int x = 0; x < size; x++)
            {
                int chunkX = x / WorldChunk.Size;
                int cellX = x % WorldChunk.Size;

                ChunkCell cell =
                    tile.Chunks[chunkX, chunkY]
                        .Cells[cellX, cellY];

                Color color = GetTerrainColor(cell);
                if (cell.ResourceDepositId != 0 && deposits.TryGetValue(cell.ResourceDepositId, out var deposit))
                    color = ApplyResourceDots(color, deposit, resourceLayers, x + tile.X * size, y + tile.Y * size);

                color = ApplySlopeShading(
                    color,
                    cell.Slope,
                    cell.Height);

                int index = y * stride + x * 3;

                // BGR
                pixels[index] = color.B;
                pixels[index + 1] = color.G;
                pixels[index + 2] = color.R;
            }
        }

        WriteableBitmap bitmap = new(
            size,
            size,
            96,
            96,
            PixelFormats.Bgr24,
            null);

        bitmap.WritePixels(
            new Int32Rect(0, 0, size, size),
            pixels,
            stride,
            0);

        bitmap.Freeze();

        return bitmap;
    }


    // Цвет биома
    private Color GetTerrainColor(ChunkCell cell)
    {
        return cell.Terrain switch
        {
            TerrainType.Water => GetWaterColor(cell.Height),
            TerrainType.Plains => GetPlainsColor(cell.Height),
            TerrainType.Forest => GetForestColor(cell.Height),
            TerrainType.Hills => GetHillColor(cell.Height),
            TerrainType.Mountains => GetMountainColor(cell.Height),
            _ => Colors.Magenta
        };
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
            ResourceType.Water => ResourceLayer.Water, ResourceType.Stone => ResourceLayer.Stone,
            ResourceType.Iron => ResourceLayer.Iron, ResourceType.Copper => ResourceLayer.Copper,
            ResourceType.Oil => ResourceLayer.Oil, ResourceType.Gas => ResourceLayer.Gas, _ => ResourceLayer.None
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
            ResourceType.Stone => Color.FromRgb(115, 115, 115), ResourceType.Iron => Color.FromRgb(188, 65, 45),
            ResourceType.Copper => Color.FromRgb(199, 117, 53), ResourceType.Oil => Color.FromRgb(30, 30, 30),
            ResourceType.Gas => Color.FromRgb(150, 100, 220), ResourceType.Water => Color.FromRgb(30, 130, 220), _ => baseColor
        };
        return Blend(baseColor, dot, 0.72);
    }

    private Color GetWaterColor(float height)
    {
        double depth = Math.Clamp(Math.Abs(height) / 45.0, 0, 1);

        return Blend(
            Color.FromRgb(125, 190, 195),
            Color.FromRgb(20, 55, 105),
            depth);
    }

    private Color GetPlainsColor(float height)
    {
        double amount = Math.Clamp(height / 3000.0, 0, 1);

        return Blend(
            Color.FromRgb(139, 174, 99),
            Color.FromRgb(157, 181, 112),
            amount);
    }

    private Color GetForestColor(float height)
    {
        double amount = Math.Clamp(height / 3000.0, 0, 1);

        return Blend(
            Color.FromRgb(39, 91, 58),
            Color.FromRgb(66, 119, 72),
            amount);
    }

    private Color GetHillColor(float height)
    {
        double amount = Math.Clamp(height / 3000.0, 0, 1);

        return Blend(
            Color.FromRgb(139, 119, 85),
            Color.FromRgb(176, 155, 119),
            amount);
    }

    private Color GetMountainColor(float height)
    {
        double elevation = Math.Clamp(height / 3000.0, 0, 1);

        if (elevation < 0.65)
        {
            return Blend(
                Color.FromRgb(75, 78, 80),
                Color.FromRgb(125, 128, 130),
                elevation / 0.65);
        }

        return Blend(
            Color.FromRgb(125, 128, 130),
            Color.FromRgb(205, 207, 208),
            (elevation - 0.65) / 0.35);
    }


    private Color ApplySlopeShading(
    Color color,
    float slope,
    float height)
    {
        if (height < 0 || slope < 16)
            return color;

        double amount = Math.Clamp(
            (slope - 16) / 20.0,
            0,
            1);

        amount *= 0.07;

        return Color.FromRgb(
            (byte)(color.R * (1 - amount)),
            (byte)(color.G * (1 - amount)),
            (byte)(color.B * (1 - amount)));
    }


    private Color Blend(Color first, Color second, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);

        return Color.FromRgb(
            (byte)(first.R + (second.R - first.R) * amount),
            (byte)(first.G + (second.G - first.G) * amount),
            (byte)(first.B + (second.B - first.B) * amount));
    }

    // Сетка тайлов
    private void DrawTileGrid(double tileSize)
    {
        if (currentWorld == null)
            return;

        Canvas grid = new()
        {
            Width = content.Width,
            Height = content.Height,
            IsHitTestVisible = false
        };

        SolidColorBrush brush = new(
            Color.FromArgb(210, 225, 230, 215));

        for (int x = 0; x <= currentWorld.Width; x++)
        {
            Line line = new()
            {
                X1 = x * tileSize,
                X2 = x * tileSize,
                Y1 = 0,
                Y2 = content.Height,
                Stroke = brush,
                StrokeThickness = 0.22
            };

            grid.Children.Add(line);
        }

        for (int y = 0; y <= currentWorld.Height; y++)
        {
            Line line = new()
            {
                X1 = 0,
                X2 = content.Width,
                Y1 = y * tileSize,
                Y2 = y * tileSize,
                Stroke = brush,
                StrokeThickness = 0.22
            };

            grid.Children.Add(line);
        }

        Panel.SetZIndex(grid, 20);

        content.Children.Add(grid);
        tileGrid = grid;
    }

    // Строительная сетка
    private void DrawConstructionGrid()
    {
        double cellSize =
            ConstructionGrid.CellSize * CellPixelSize;

        Pen pen = new(
            new SolidColorBrush(
                Color.FromArgb(105, 20, 29, 34)),
            0.16);

        pen.Freeze();

        GeometryGroup geometry = new();

        geometry.Children.Add(
            new LineGeometry(
                new Point(cellSize, 0),
                new Point(cellSize, cellSize)));

        geometry.Children.Add(
            new LineGeometry(
                new Point(0, cellSize),
                new Point(cellSize, cellSize)));

        geometry.Freeze();

        GeometryDrawing drawing = new(null, pen, geometry);
        drawing.Freeze();

        DrawingBrush brush = new(drawing)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            Viewbox = new Rect(0, 0, cellSize, cellSize),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, cellSize, cellSize),
            ViewportUnits = BrushMappingMode.Absolute
        };

        brush.Freeze();

        constructionGrid = new Rectangle
        {
            Width = content.Width,
            Height = content.Height,
            Fill = brush,
            IsHitTestVisible = false
        };

        Panel.SetZIndex(constructionGrid, 10);

        content.Children.Add(constructionGrid);
    }

    // LOD сеток
    private void UpdateLod()
    {
        double zoom = scale.ScaleX;

        if (tileGrid != null)
        {
            tileGrid.Visibility =
                ShowGrid && zoom >= TileGridZoom
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }

        if (constructionGrid != null)
        {
            constructionGrid.Visibility = Visibility.Collapsed;
        }
        roadLayer?.ShowGrid(ShowGrid && zoom >= 1);
    }

    private void CenterMap()
    {
        if (currentWorld == null)
            return;

        translate.X =
            (viewport.ActualWidth -
             content.Width * scale.ScaleX) / 2;

        translate.Y =
            (viewport.ActualHeight -
             content.Height * scale.ScaleY) / 2;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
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

        if (mapAction != null && e.ChangedButton == MouseButton.Left)
        {
            if (ScreenToCell(e.GetPosition(viewport)) is { } cell) mapAction(ToRoadCell(cell));
            else Feedback(NotificationLevel.Error, "Действие на карте", "Клик находится за пределами карты. Выберите клетку внутри мира.");
            e.Handled = true;
            return;
        }

        if (isToolActive && e.ChangedButton == MouseButton.Left)
        {
            if (construction == null || ScreenToCell(e.GetPosition(viewport)) is null)
            { Feedback(NotificationLevel.Error, MapActionTitle, "Начало участка находится за пределами карты или мир ещё не готов."); e.Handled = true; return; }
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
        if (!hasDragged && mapAction == null && !isToolActive && currentWorld != null && ScreenToCell(e.GetPosition(viewport)) is { } raw)
        {
            double x = (e.GetPosition(viewport).X - translate.X) / scale.ScaleX / (ConstructionGrid.CellSize * CellPixelSize);
            double y = (e.GetPosition(viewport).Y - translate.Y) / scale.ScaleY / (ConstructionGrid.CellSize * CellPixelSize);
            double radius = 8 / (scale.ScaleX * ConstructionGrid.CellSize * CellPixelSize);
            var resident = currentWorld.City.Residents.Where(r => r.IsAlive)
                .OrderBy(r => Math.Pow(r.Position.X - x, 2) + Math.Pow(r.Position.Y - y, 2))
                .FirstOrDefault(r => Math.Pow(r.Position.X - x, 2) + Math.Pow(r.Position.Y - y, 2) <= radius * radius);
            var building = currentWorld.City.Buildings.FirstOrDefault(b => b.Cell == ToRoadCell(raw));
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
        double mapWidth = content.Width * scale.ScaleX;
        double mapHeight = content.Height * scale.ScaleY;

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
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (isDragging && IsCtrlPressed())
        {
            Point ctrlPosition = e.GetPosition(viewport);
            Vector ctrlDifference = ctrlPosition - lastMousePosition;
            if ((ctrlPosition - dragStart).Length > 3) hasDragged = true;
            translate.X += ctrlDifference.X;
            translate.Y += ctrlDifference.Y;
            ClampTranslation();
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
        translate.X += difference.X;
        translate.Y += difference.Y;
        ClampTranslation();
        lastMousePosition = position;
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

        double contentX = (screenPoint.X - translate.X) / scale.ScaleX;
        double contentY = (screenPoint.Y - translate.Y) / scale.ScaleY;

        int cellX = (int)Math.Floor(contentX / CellPixelSize);
        int cellY = (int)Math.Floor(contentY / CellPixelSize);

        if (cellX < 0 || cellY < 0 ||
            cellX >= currentWorld.TotalCellWidth ||
            cellY >= currentWorld.TotalCellHeight)
            return null;

        return (cellX, cellY);
    }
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
        double factor = e.Delta > 0 ? 1.12 : 1.0 / 1.12;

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
        UpdateLod();
    }
    private BitmapSource CreateRoadBitmap(Road road, IReadOnlyDictionary<RoadCell, Road> roads)
    {
        const int size = 40;

        Color baseColor = road.Type switch
        {
            RoadType.Dirt => Color.FromRgb(142, 103, 65),
            RoadType.Highway => Color.FromRgb(38, 43, 50),
            _ => Color.FromRgb(65, 68, 73)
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
            if ((x + y) % 11 == 0 && c.A != 0) c = edgeColor;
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
