using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Library.Commerce;
using Library.ConstructionIndustry;
using Library.Models;
using CityFoundation.Rendering;
using CityFoundation.ViewModels;
using CityFoundation.ViewModels.Personnel;
using CityFoundation.ViewModels.Textile;
using CityFoundation.ViewModels.Mining;
using CityFoundation.Services;
using Microsoft.Win32;
using System.Windows.Threading;
using Library.Population;
using Library.Textile;
using Library.Healthcare;
using Library.Education;
using Library.Industry;
using System.Windows.Media;
using Library.FireService;
using CityFoundation.ViewModels.FireService;
using Library.PoliceService;
using CityFoundation.ViewModels.PoliceService;

namespace CityFoundation;

public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel = new();
    private readonly Stopwatch elapsed = new();
    private TimeSpan lastRenderingTime = TimeSpan.MinValue;
    private double frameMeasurementSeconds;
    private int measuredFrames;
    private WorldMapRenderer? renderer;
    private readonly World? initialWorld;
    private bool isInitializing;
    private string? _activeCategory;
    private string? _activeTool;
    private BudgetWindow? budgetWindow;
    private bool resourcesVisible;



    private bool _exitConfirmed;

    public MainWindow() : this(null) { }

    public MainWindow(World? world)
    {
        InitializeComponent();
        initialWorld = world;
        DataContext = viewModel;
        viewModel.CityChanged += () =>
        { if (viewModel.IsReady) { renderer?.RefreshCity(viewModel.SelectedResidentId, viewModel.PreviewRoute); terminalWindow?.RefreshFromCity(); busStopWindow?.RefreshFromCity(); transitControlWindow?.RefreshFromCity(); } };
        viewModel.FocusCityRequested += () => renderer?.FocusCity();
        viewModel.FocusResidentRequested += position => renderer?.FocusPosition(position);
        Closed += (_, _) => { CompositionTarget.Rendering -= OnRendering; elapsed.Stop(); renderer?.Dispose(); };
    }
    private void OnRendering(object? sender, EventArgs e)
    {
        if (e is RenderingEventArgs args)
        {
            if (args.RenderingTime == lastRenderingTime) return;
            lastRenderingTime = args.RenderingTime;
        }
        // Resuming after a resize or a stalled UI must not teleport the entire city in one catch-up frame.
        var delta = elapsed.Elapsed;
        elapsed.Restart();
        frameMeasurementSeconds += delta.TotalSeconds;
        measuredFrames++;
        if (frameMeasurementSeconds >= 1)
        {
            viewModel.UpdateFrameRate(measuredFrames / frameMeasurementSeconds);
            frameMeasurementSeconds = 0; measuredFrames = 0;
        }
        viewModel.Advance(delta > TimeSpan.FromMilliseconds(100) ? TimeSpan.FromMilliseconds(100) : delta);
    }
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ExitBuildMode();
            e.Handled = true;
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) ExitBuildMode();
    }

    private void ExitBuildMode()
    {
        renderer?.ClearPaintBrush();
        _activeTool = null;
        _activeCategory = null;
        SubMenuBorder.Visibility = Visibility.Collapsed;
        Keyboard.ClearFocus();
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (isInitializing) return;
        isInitializing = true;
        renderer = new WorldMapRenderer(MapViewport, MapContent) { ViewportInsets = new Thickness(350, 80, 210, 135) };
        renderer.ResidentSelected += viewModel.SelectResident;
        renderer.BuildingSelected += OpenBuildingCard;
        renderer.FeedbackRequested += (level, title, reason) => viewModel.Notifications.Publish(level, title, reason);
        await RunOperationAsync("Подготовка мира...", async () =>
        {
            if (initialWorld != null)
            {
                viewModel.Attach(initialWorld);
            }
            else if (File.Exists(SavePaths.Automatic))
            {
                await viewModel.LoadAsync(SavePaths.Automatic);
            }
            else
            {
                await viewModel.CreateAsync();
            }
            await RenderWorldAsync();
            if (initialWorld == null) await viewModel.SaveAsync(SavePaths.Automatic);
        });
        elapsed.Restart();
        CompositionTarget.Rendering += OnRendering;
    }

    private async Task RenderWorldAsync()
    {
        housingCard?.Close(); housingCard = null;
        housingBrowser?.Close(); housingBrowser = null;
        terminalWindow?.Close(); terminalWindow = null;
        busStopWindow?.Close(); busStopWindow = null;
        transitControlWindow?.Close(); transitControlWindow = null;
        industryWindow?.Close(); industryWindow = null;
        //закрываем окна коммерции при смене мира
        commerceWindow?.Close(); commerceWindow = null;
        commerceCard?.Close(); commerceCard = null;
        //закрываем окна строительной промышленности при смене мира
        constructionWindow?.Close(); constructionWindow = null;
        constructionCard?.Close(); constructionCard = null;
        fireList?.Close(); fireList = null;
        fireCard?.Close(); fireCard = null;
        policeList?.Close(); policeList = null;
        policeCard?.Close(); policeCard = null;
        viewModel.Status = "Отрисовка карты...";
        await renderer!.SetWorldAsync(viewModel.World!);
        if (viewModel.World!.City.Buildings.Count > 0) renderer.FocusCity();
    }

    private async Task RunOperationAsync(string status, Func<Task> action)
    {
        if (viewModel.IsBusy) { viewModel.EnsureReady(status); return; }
        ExitBuildMode();
        viewModel.IsBusy = true;
        viewModel.Status = status;
        try { await action(); }
        catch (Exception ex)
        {
            viewModel.ReportException(status.TrimEnd('.'), ex);
        }
        finally
        {
            viewModel.IsBusy = false;
            if (viewModel.Status == "Отрисовка карты...") viewModel.Status = "Город готов. Можно построить район самостоятельно или создать демонстрационный.";
            elapsed.Restart();
        }
    }

    private async void NewWorldMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (viewModel.IsBusy) { viewModel.EnsureReady("Новый мир"); return; }
        if (MessageBox.Show(this, "Создать новый мир? Несохранённые изменения будут потеряны.", "Новый мир",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        await RunOperationAsync("Генерация нового мира...", async () =>
        {
            await viewModel.CreateAsync();
            await RenderWorldAsync();
            await viewModel.SaveAsync(SavePaths.Automatic);
        });
    }

    private async void SaveMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (!viewModel.EnsureReady("Сохранение мира")) return;
        try
        {
            var path = ChooseSavePath();
            if (path == null) { viewModel.Notifications.Information("Сохранение отменено", "Файл не выбран. Мир не сохранён."); return; }
            await RunOperationAsync("Сохранение мира...", async () => { await viewModel.SaveAsync(path); viewModel.Status = "Мир сохранён: " + path; });
        }
        catch (Exception ex) { viewModel.ReportException("Сохранение мира", ex); }
    }

    private async void LoadMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (viewModel.IsBusy) { viewModel.EnsureReady("Загрузка мира"); return; }
        try
        {
            var dialog = new OpenFileDialog { Filter = "Миры CitySim (*.sav)|*.sav", InitialDirectory = SavePaths.DirectoryPath };
            if (dialog.ShowDialog(this) != true) { viewModel.Notifications.Information("Загрузка отменена", "Файл мира не выбран."); return; }
            if (viewModel.HasWorld && MessageBox.Show(this, "Загрузить мир? Несохранённые изменения будут потеряны.",
                "Загрузка", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await RunOperationAsync("Загрузка мира...", async () =>
            {
                await viewModel.LoadAsync(dialog.FileName);
                await RenderWorldAsync();
            });
        }
        catch (Exception ex) { viewModel.ReportException("Загрузка мира", ex); }
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e) => Close();
    private void AboutMenuItem_Click(object sender, RoutedEventArgs e) => MessageBox.Show(this,
        "CitySim — учебный проект.\nМоделирование городской инфраструктуры.", "О программе");

    private string? ChooseSavePath()
    {
        Directory.CreateDirectory(SavePaths.DirectoryPath);
        var dialog = new SaveFileDialog
        {
            Filter = "Миры CitySim (*.sav)|*.sav",
            DefaultExt = ".sav",
            FileName = "Мой город.sav",
            InitialDirectory = SavePaths.DirectoryPath,
            AddExtension = true
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (_exitConfirmed) return;
        if (viewModel.IsBusy) { e.Cancel = true; viewModel.ReportFailure("Закрытие окна", "Дождитесь завершения текущего расчёта, загрузки или сохранения."); return; }
        if (!viewModel.HasWorld) return;
        var result = MessageBox.Show(this, "Сохранить мир перед выходом?", "Выход", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (result == MessageBoxResult.Cancel) { e.Cancel = true; return; }
        if (result == MessageBoxResult.Yes)
        {
            try
            {
                var path = ChooseSavePath();
                if (path == null) { e.Cancel = true; viewModel.Notifications.Information("Выход отменён", "Файл сохранения не выбран. Окно оставлено открытым, чтобы не потерять изменения."); return; }
                renderer?.ClearPaintBrush(); viewModel.Save(path);
            }
            catch (Exception ex)
            {
                viewModel.ReportException("Не удалось сохранить мир перед выходом", ex);
                e.Cancel = true; return;
            }
        }
        _exitConfirmed = true;
    }
    // Кнопки инструментов в категориях
    private void GridVisibilityChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (!viewModel.EnsureReady("Отображение сетки") || renderer == null || sender is not MenuItem item) return;
        renderer.ShowGrid = item.IsChecked;
        renderer.RefreshGridVisibility();
    }

    private async void TerrainMode_Click(object sender, RoutedEventArgs e)
    {
        if (!viewModel.EnsureReady("Режим рельефа") || renderer == null)
        { TerrainModeMenu.IsChecked = renderer?.UseTerrainMesh ?? true; return; }
        await RunOperationAsync("Переключение рельефа...", async () =>
        {
            await renderer.SetTerrainMeshModeAsync(TerrainModeMenu.IsChecked);
            renderer.FocusCity();
            viewModel.Status = TerrainModeMenu.IsChecked ? "Объёмный low-poly рельеф включён." : "Плоская стилизованная карта включена.";
        });
    }
    private void FocusHill_Click(object sender, RoutedEventArgs e)
    {
        if (!viewModel.EnsureReady("Показать холм")) return;
        ExitBuildMode();
        if (renderer?.FocusHill() != true) viewModel.ReportFailure("Показать холм", "Сначала включите объёмный рельеф в меню «Вид».");
        else viewModel.Status = "Камера наведена на выраженный участок рельефа.";
    }

    private void ToolbarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (renderer != null) renderer.ViewportInsets = new Thickness(350, 80, 210, Math.Max(135, e.NewSize.Height + 30));
    }

    private void CategoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (!viewModel.EnsureReady("Выбор инструмента")) return;
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (_activeCategory == tag)
        {
            renderer?.ClearPaintBrush();
            SubMenuBorder.Visibility = Visibility.Collapsed;
            _activeCategory = null; _activeTool = null; return;
        }
        _activeCategory = tag; _activeTool = null;
        renderer?.ClearPaintBrush();
        SubMenuPanel.Children.Clear();
        SubMenuTitle.Text = GetCategoryTitle(tag);
        foreach (var tool in tag == "Roads" ? GetRoadTools() : GetToolsForCategory(tag))
        {
            var b = new Button { Content = GetToolLabel(tool), Tag = tool };
            if (tag is not ("Roads" or "Housing" or "Industry" or "Commerce" or "ConstructionIndustry" or "Services" or "Population" or "Transport" or "Nature" or "Economy" or "Extraction"))
            {
                b.ToolTip = "Этот раздел пока недоступен.";
                ToolTipService.SetShowOnDisabled(b, true);
            }
            b.SetResourceReference(StyleProperty, "SubmenuButtonStyle");
            if (tool == "POP_Demo") b.Command = viewModel.DemoCommand;
            else if (tool == "POP_Bus") b.Command = viewModel.BusLineCommand;
            b.Click += ToolButton_Click;
            SubMenuPanel.Children.Add(b);
        }
        SubMenuBorder.Visibility = Visibility.Visible;
    }

    private static IEnumerable<string> GetRoadTools() => new[]
    {
        "ROAD_Dirt_TwoWay", "ROAD_Dirt_OneWay",
        "ROAD_Ordinary_TwoWay", "ROAD_Ordinary_OneWay",
        "ROAD_Erase", "ROUTE_Car", "ROUTE_Walk", "ROAD_Cancel"
    };

    private static string GetToolLabel(string tool) => tool switch
    {
        "ROAD_Dirt_TwoWay" => "Грунтовая · двухсторонняя",
        "ROAD_Dirt_OneWay" => "Грунтовая · односторонняя",
        "ROAD_Ordinary_TwoWay" => "Обычная · двухсторонняя",
        "ROAD_Ordinary_OneWay" => "Обычная · односторонняя",
        "ROAD_Erase" => "Стереть дорогу",
        "ROAD_Cancel" => "Отмена (Esc)",
        "ROUTE_Car" => "Маршрут авто",
        "ROUTE_Walk" => "Маршрут пешком",
        "HOME_Detached" => "Частный дом · 1 семья",
        "HOME_Apartment" => "Многоквартирный · 2–5 этажей",
        "HOME_HighRise" => "Высотный · 6–9 этажей",
        "HOME_List" => "Список домов",
        "BUILD_Workplace" => "Рабочие места · 20",
        "BUILD_FactoryWorkshop" => "Построить цех завода",
        "BUILD_AutoPlant" => "Построить автозавод",
        "TEXTILE_Build" => "Построить текстильную фабрику",
        "TEXTILE_List" => "Текстильные предприятия",
        "INDUSTRY_Manager" => "Переработка ресурсов и энергетика",
        "COM_Shop" => "Построить магазин",
        "COM_Cafe" => "Построить кафе",
        "COM_Gas" => "Построить автозаправку",
        "COM_List" => "Список коммерческих объектов",
        "CON_Cement" => "Цементный завод",
        "CON_Concrete" => "Бетонный завод",
        "CON_Brick" => "Кирпичный завод",
        "CON_Company" => "Строительная организация",
        "CON_List" => "Управление стройиндустрией",
        "EDU_School" => "Школа",
        "EDU_College" => "Колледж",
        "EDU_University" => "Университет",
        "EDU_List" => "Список учебных заведений",
        "MED_Clinic" => "Поликлиника",
        "MED_Hospital" => "Городская больница",
        "MED_PrivateHospital" => "Частная больница",
        "MED_Center" => "Медцентр",
        "MED_List" => "Список мед. учреждений",
        "BUILD_Airport" => "Построить аэропорт",
        "BUILD_Seaport" => "Построить морской порт",
        "BUILD_BusStop" => "Построить автобусную остановку",
        "BUILD_TransitControlCenter" => "Построить управление автобусными маршрутами",
        "BUILD_Erase" => "Снести здание",
        "POP_Settle" => "Заселить семью",
        "POP_Demo" => "Демонстрационный район",
        "POP_Bus" => "Автобус по зданиям",
        "POP_Personnel" => "Кадровая политика",
        "FIRE_Post" => "Пожарный пост · 1 авто",
        "FIRE_Station" => "Пожарная часть · 3 авто",
        "FIRE_Center" => "Центр МЧС · 5 авто",
        "FIRE_List" => "Пожарные части (МЧС)",
        "POLICE_Post" => "Опорный пункт · 1 авто",
        "POLICE_Department" => "Отдел полиции · 3 авто",
        "POLICE_Swat" => "База ОМОН · 4 авто",
        "POLICE_Prison" => "Колония (УИС) · 40 мест",
        "POLICE_List" => "Полиция и УИС",
        "EXT_Iron" => "Железный рудник",
        "EXT_Oil" => "Нефтяная вышка",
        "EXT_Copper" => "Медный рудник",
        "EXT_Wood" => "Лесопилка",
        "EXT_Gas" => "Газовая скважина",
        "NAT_Resources" => "Природные ресурсы",
        "EXT_Open" => "Открыть панель",
        _ => tool
    };

    // Сохраняет выбранный инструмент (из подменю) в переменную _activeTool
    private void ToolButton_Click(object sender, RoutedEventArgs e)
    {
        if (!viewModel.EnsureReady("Выбор инструмента")) return;
        if (sender is not Button btn) return;
        _activeTool = btn.Tag?.ToString();

        renderer?.ClearPaintBrush();
        if (_activeTool == "NAT_Resources")
        {
            resourcesVisible = !resourcesVisible;

            renderer?.SetResourcesVisible(resourcesVisible);

            ResourcesLegend.Visibility = resourcesVisible
            ? Visibility.Visible
            : Visibility.Collapsed;

            viewModel.Status = resourcesVisible
                ? "Отображаются природные ресурсы."
                : "Отображение природных ресурсов выключено.";

            return;
        }
        if (_activeTool == "Бюджет")
        {
            OpenBudget();
            return;
        }
        if (_activeTool == "Налоги")
        {
            OpenTaxes();
            return;
        }
        if (_activeTool == "HOME_List") { OpenHousingBrowser(); return; }
        if (_activeTool == "POP_Personnel") { OpenPersonnel(); return; }
        if (_activeTool == "TEXTILE_List") { OpenTextileList(); return; }
        if (_activeTool == "FIRE_List") { OpenFireStationList(); return; }
        if (_activeTool is "FIRE_Post" or "FIRE_Station" or "FIRE_Center")
        {
            var fireType = _activeTool switch
            {
                "FIRE_Post" => FireStationType.FirePost,
                "FIRE_Center" => FireStationType.EmercomCenter,
                _ => FireStationType.FireStation
            };
            renderer?.SetMapTool(cell => viewModel.PlaceFireStation(cell, fireType), groundPlacement: true);
            viewModel.Status = "Выберите свободную пригодную клетку рядом с дорогой для подразделения МЧС.";
            return;
        }
        if (_activeTool == "POLICE_List") { OpenPoliceFacilityList(); return; }
        if (_activeTool is "POLICE_Post" or "POLICE_Department" or "POLICE_Swat" or "POLICE_Prison")
        {
            var policeType = _activeTool switch
            {
                "POLICE_Post" => PoliceFacilityType.PolicePost,
                "POLICE_Swat" => PoliceFacilityType.SwatBase,
                "POLICE_Prison" => PoliceFacilityType.CorrectionalFacility,
                _ => PoliceFacilityType.PoliceDepartment
            };
            renderer?.SetMapTool(cell => viewModel.PlacePoliceFacility(cell, policeType), groundPlacement: true);
            viewModel.Status = "Выберите свободную пригодную клетку рядом с дорогой для подразделения полиции / УИС.";
            return;
        }
        if (_activeTool == "INDUSTRY_Manager") { OpenIndustryManager(); return; }
        //инструменты коммерции
        if (_activeTool == "COM_List") { OpenCommerceManager(); return; }
        if (_activeTool is "COM_Shop" or "COM_Cafe" or "COM_Gas")
        {
            var commerceType = _activeTool switch
            {
                "COM_Cafe" => CommerceType.Cafe,
                "COM_Gas" => CommerceType.GasStation,
                _ => CommerceType.Shop
            };
            renderer?.SetMapTool(cell => viewModel.PlaceCommerceFacility(cell, commerceType), groundPlacement: true);
            viewModel.Status = "Выберите свободную клетку рядом с дорогой для коммерческого объекта.";
            return;
        }
        //инструменты строительной промышленности
        if (_activeTool == "CON_List") { OpenConstructionManager(); return; }
        if (_activeTool is "CON_Cement" or "CON_Concrete" or "CON_Brick" or "CON_Company")
        {
            var constructionType = _activeTool switch
            {
                "CON_Concrete" => ConstructionFacilityType.ConcretePlant,
                "CON_Brick" => ConstructionFacilityType.BrickFactory,
                "CON_Company" => ConstructionFacilityType.ConstructionCompany,
                _ => ConstructionFacilityType.CementPlant
            };
            renderer?.SetMapTool(cell => viewModel.PlaceConstructionFacility(cell, constructionType), groundPlacement: true);
            viewModel.Status = "Выберите свободную клетку рядом с дорогой для предприятия стройиндустрии.";
            return;
        }
        if (_activeTool == "TEXTILE_Build")
        {
            renderer?.SetMapTool(viewModel.PlaceTextileFactory, groundPlacement: true);
            viewModel.Status = "Выберите свободную пригодную клетку рядом с дорогой.";
            return;
        }

        if (_activeTool == "MED_List") { OpenMedicalList(); return; }
        if (_activeTool == "MED_Clinic") { renderer?.SetMapTool(viewModel.PlaceMedicalClinic, groundPlacement: true); viewModel.Status = "Выберите клетку для поликлиники."; return; }
        if (_activeTool == "MED_Hospital") { renderer?.SetMapTool(viewModel.PlaceMedicalHospital, groundPlacement: true); viewModel.Status = "Выберите клетку для больницы."; return; }
        if (_activeTool == "MED_PrivateHospital") { renderer?.SetMapTool(viewModel.PlaceMedicalPrivateHospital, groundPlacement: true); viewModel.Status = "Выберите клетку для частной больницы."; return; }
        if (_activeTool == "MED_Center") { renderer?.SetMapTool(viewModel.PlaceMedicalCenter, groundPlacement: true); viewModel.Status = "Выберите клетку для медцентра."; return; }

        if (_activeTool == "EDU_School") { renderer?.SetMapTool(viewModel.PlaceSchool, groundPlacement: true); viewModel.Status = "Выберите клетку для школы."; return; }
        if (_activeTool == "EDU_College") { renderer?.SetMapTool(viewModel.PlaceCollege, groundPlacement: true); viewModel.Status = "Выберите клетку для колледжа."; return; }
        if (_activeTool == "EDU_University") { renderer?.SetMapTool(viewModel.PlaceUniversity, groundPlacement: true); viewModel.Status = "Выберите клетку для университета."; return; }
        if (_activeTool == "EDU_List") { OpenEducationList(); return; }

        if (_activeTool is "ROUTE_Car" or "ROUTE_Walk")
        {
            viewModel.BeginRoute(_activeTool == "ROUTE_Car" ? TravelMode.Vehicle : TravelMode.Pedestrian);
            renderer?.SetMapTool(viewModel.SelectRouteCell); return;
        }
        if (_activeTool?.StartsWith("HOME_", StringComparison.Ordinal) == true &&
            Enum.TryParse<HousingType>(_activeTool[5..], out var housingType))
        {
            renderer?.SetMapTool(cell =>
            {
                if (!viewModel.EnsureReady("Строительство дома")) return;
                if (housingType == HousingType.Detached) viewModel.PlaceHome(cell, housingType, 1);
                else
                {
                    var dialog = new HousingBuildDialog(this, housingType);
                    if (dialog.ShowDialog() == true) viewModel.PlaceHome(cell, housingType, dialog.Model.Floors);
                }
            }, groundPlacement: true);
            viewModel.Status = "Выберите клетку рядом с дорогой. Для многоквартирного дома укажите этажность.";
            return;
        }
        if (_activeTool == "BUILD_Erase") { renderer?.SetMapTool(ConfirmBuildingRemoval); viewModel.Status = "Выберите здание для сноса."; return; }
        if (_activeTool == "POP_Settle") { renderer?.SetMapTool(viewModel.SettleFamily); viewModel.Status = "Выберите жилой дом. Семья займёт четыре места."; return; }
        if (_activeTool?.StartsWith("BUILD_", StringComparison.Ordinal) == true &&
            Enum.TryParse<BuildingKind>(_activeTool[6..], out var kind))
        {
            renderer?.SetMapTool(cell => viewModel.PlaceBuilding(cell, kind), groundPlacement: true);
            viewModel.Status = "Выберите свободную клетку рядом с дорогой для здания."; return;
        }

        if (_activeTool?.StartsWith("ROAD_", StringComparison.Ordinal) == true)
        {
            if (_activeTool == "ROAD_Cancel")
            {
                ExitBuildMode();
                return;
            }
            switch (_activeTool)
            {
                case "ROAD_Dirt_TwoWay": renderer?.SetRoadTool(RoadType.Dirt, RoadDirection.TwoWay); break;
                case "ROAD_Dirt_OneWay": renderer?.SetRoadTool(RoadType.Dirt, RoadDirection.OneWay); break;
                case "ROAD_Ordinary_TwoWay": renderer?.SetRoadTool(RoadType.Ordinary, RoadDirection.TwoWay); break;
                case "ROAD_Ordinary_OneWay": renderer?.SetRoadTool(RoadType.Ordinary, RoadDirection.OneWay); break;
                case "ROAD_Erase": renderer?.SetEraseMode(); break;
                default: viewModel.ReportFailure("Выбор инструмента", "Этот дорожный инструмент пока не реализован."); break;
            }
            viewModel.Status = _activeTool == "ROAD_Erase" ? "Выберите дорогу для сноса или протяните участок с зажатой ЛКМ."
                : "Тяните дорогу с зажатой ЛКМ вдоль одной из диагоналей сетки. Между параллельными улицами нужны два пустых ряда. Жёлтые клетки — места для зданий.";
            return;
        }
        if (_activeTool is "Парк" or "Велодорожка" or "Озеленение" or "Пруд" or "Ель" or "Лиственное дерево" or "Тополь")
        {
            if (_activeTool == "Велодорожка")
            {
                renderer?.SetMapLineTool(PlaceBicyclePath);
                viewModel.Status = "Зажмите левую кнопку мыши и протяните линию для велодорожки.";
            }
            else
            {
                renderer?.SetMapTool(PlaceNatureObject, groundPlacement: true);
                viewModel.Status = $"Выберите клетку карты для размещения: {_activeTool}.";
            }

            return;
        }

        if (_activeTool == "EXT_Iron")
        {
            renderer?.SetMapTool(cell => viewModel.PlaceIronMine(cell), groundPlacement: true);
            viewModel.Status = "Выберите клетку рядом с железным месторождением.";
            return;
        }
        if (_activeTool == "EXT_Oil")
        {
            renderer?.SetMapTool(cell => viewModel.PlaceOilRig(cell), groundPlacement: true);
            viewModel.Status = "Выберите клетку рядом с нефтяным месторождением.";
            return;
        }
        if (_activeTool == "EXT_Copper")
        {
            renderer?.SetMapTool(cell => viewModel.PlaceCopperMine(cell), groundPlacement: true);
            viewModel.Status = "Выберите клетку рядом с медным месторождением.";
            return;
        }
        if (_activeTool == "EXT_Wood")
        {
            renderer?.SetMapTool(cell => viewModel.PlaceWoodMill(cell), groundPlacement: true);
            viewModel.Status = "Выберите свободную клетку у дороги для лесопилки.";
            return;
        }
        if (_activeTool == "EXT_Gas")
        {
            renderer?.SetMapTool(cell => viewModel.PlaceGasWell(cell), groundPlacement: true);
            viewModel.Status = "Выберите клетку рядом с газовым месторождением.";
            return;
        }
       

        if (_activeTool is not ("POP_Demo" or "POP_Bus"))
            viewModel.ReportFailure("Инструмент недоступен", $"«{btn.Content}» пока не реализован. Сейчас доступны дороги, здания, заселение, жители, маршруты и автобусы.");


    }

    private void PlaceNatureObject(RoadCell cell)
    {
        if (!viewModel.EnsureReady("Размещение объекта природы"))
            return;

        if (viewModel.World == null || _activeTool == null)
            return;

        try
        {
            var service = new NaturePlacementService(viewModel.World);

            switch (_activeTool)
            {
                case "Парк":
                    service.PlacePark(cell.X, cell.Y, 1, 1);
                    break;

                case "Озеленение":
                    service.PlaceGreenery(cell.X, cell.Y, 1, 1);
                    break;

                case "Пруд":
                    service.PlacePond(cell.X, cell.Y, 1, 1, 1.5);
                    break;

                case "Ель":
                    service.PlaceTree(cell.X, cell.Y, TreeModelType.Spruce);
                    break;

                case "Лиственное дерево":
                    service.PlaceTree(cell.X, cell.Y, TreeModelType.Deciduous);
                    break;

                case "Тополь":
                    service.PlaceTree(cell.X, cell.Y, TreeModelType.Poplar);
                    break;
            }

            renderer?.RefreshNatureObjects();

            viewModel.Status = $"Объект «{_activeTool}» успешно размещён.";
        }
        catch (Exception ex)
        {
            viewModel.ReportFailure("Размещение объекта природы", ex.Message);
        }
    }

    private void PlaceBicyclePath(RoadCell start, RoadCell end)
    {
        if (!viewModel.EnsureReady("Размещение велодорожки"))
            return;

        if (viewModel.World == null)
            return;

        try
        {
            var service = new NaturePlacementService(viewModel.World);

            int dx = Math.Abs(end.X - start.X);
            int dy = Math.Abs(end.Y - start.Y);

            bool horizontal = dx >= dy;

            int x = horizontal ? Math.Min(start.X, end.X) : start.X;
            int y = horizontal ? start.Y : Math.Min(start.Y, end.Y);

            int length = horizontal ? dx + 1 : dy + 1;

            service.PlaceBicyclePath(x, y, length, 1, horizontal);

            renderer?.RefreshNatureObjects();

            viewModel.Status = "Велодорожка успешно размещена.";
        }
        catch (Exception ex)
        {
            viewModel.ReportFailure("Размещение велодорожки", ex.Message);
        }
    }

    private HousingCardWindow? housingCard;
    private HousingBrowserWindow? housingBrowser;
    private PersonnelWindow? personnelWindow;
    private TextileFactoryListWindow? textileList;
    private TextileFactoryCardWindow? textileCard;
    private FireStationListWindow? fireList;
    private FireStationCardWindow? fireCard;
    private PoliceFacilityListWindow? policeList;
    private PoliceFacilityCardWindow? policeCard;
    private IndustryWindow? industryWindow;
    private IndustryFacilityCardWindow? industryFacilityCard;
    private CommerceWindow? commerceWindow;
    private CommerceCardWindow? commerceCard;
    private ConstructionWindow? constructionWindow;
    private ConstructionFacilityCardWindow? constructionCard;
    private TerminalWindow? terminalWindow;
    private BusStopWindow? busStopWindow;
    private TransitControlWindow? transitControlWindow;

    private void OpenBuildingCard(Guid id)
    {
        if (!viewModel.EnsureReady("Выбор здания")) return;
        var building = viewModel.World!.City.Buildings.FirstOrDefault(b => b.Id == id);
        if (building?.Kind is BuildingKind.Airport or BuildingKind.Seaport) OpenTerminal(id);
        else if (building?.Kind == BuildingKind.BusStop) OpenBusStop(id);
        else if (building?.Kind == BuildingKind.TransitControlCenter) OpenTransitControl(id);
        else if (viewModel.World!.City.Industry.Processors.Any(p => p.BuildingId == id) ||
                 viewModel.World.City.Industry.PowerPlants.Any(p => p.BuildingId == id)) OpenIndustryFacilityCard(id);
        else if (TextileFactoryService.Find(viewModel.World!, id) != null) OpenTextileCard(id);
        else if (MedicalFacilityService.Find(viewModel.World!, id) != null) OpenMedicalCard(id);
        else if (EducationFacilityService.Find(viewModel.World!, id) != null) OpenEducationCard(id);
        else if (FireStationService.Find(viewModel.World!, id) != null) OpenFireStationCard(id);
        else if (PoliceFacilityService.Find(viewModel.World!, id) != null) OpenPoliceFacilityCard(id);
        //клик по коммерческому зданию открывает его карточку
        else if (CommerceService.Find(viewModel.World!, id) != null) OpenCommerceCard(id);
        //клик по предприятию стройиндустрии открывает его карточку
        else if (ConstructionIndustryService.Find(viewModel.World!, id) != null) OpenConstructionFacilityCard(id);
        else OpenHousingCard(id);
    }

    private void OpenTerminal(Guid id)
    {
        if (!viewModel.EnsureReady("Открытие транспортного терминала")) return;
        if (terminalWindow != null)
        {
            if (terminalWindow.DataContext is Guid existing && existing == id) { terminalWindow.Activate(); return; }
            terminalWindow.Close();
        }
        terminalWindow = new TerminalWindow(this, viewModel, id) { DataContext = id };
        terminalWindow.Closed += (_, _) => terminalWindow = null;
        terminalWindow.Show();
    }

    private void OpenBusStop(Guid id)
    {
        if (!viewModel.EnsureReady("Открытие автобусной остановки")) return;
        if (busStopWindow?.DataContext is Guid existing && existing == id) { busStopWindow.Activate(); return; }
        busStopWindow?.Close();
        busStopWindow = new BusStopWindow(this, viewModel, id) { DataContext = id };
        busStopWindow.Closed += (_, _) => busStopWindow = null;
        busStopWindow.Show();
    }

    private void OpenTransitControl(Guid id)
    {
        if (!viewModel.EnsureReady("Открытие управления общественным транспортом")) return;
        if (transitControlWindow != null) { transitControlWindow.Activate(); return; }
        transitControlWindow = new TransitControlWindow(this, viewModel, id);
        transitControlWindow.Closed += (_, _) => transitControlWindow = null;
        transitControlWindow.Show();
    }

    private void OpenPersonnel(Guid? organizationId = null)
    {
        if (!viewModel.EnsureReady("Кадровая политика")) return;
        if (personnelWindow != null)
        {
            if (organizationId is Guid id && personnelWindow.DataContext is PersonnelViewModel model)
                model.FocusOrganization(id);
            personnelWindow.Activate();
            return;
        }
        personnelWindow = new PersonnelWindow(this, new PersonnelViewModel(viewModel, organizationId));
        personnelWindow.Closed += (_, _) => personnelWindow = null;
        personnelWindow.Show();
    }


    private Guid? PlaceIndustryProcessor(RoadCell cell, ResourceType resource, MaterialType output)
    {
        Guid? id = null;
        var world = viewModel.World!;
        viewModel.RunModuleAction(world, "Строительство перерабатывающего предприятия", () =>
        {
            var building = new CityBuildingService().Place(world, cell, BuildingKind.Workplace);
            new IndustryService().RegisterProcessor(world, building.Id, resource, output);
            building.Name = $"Переработка: {resource switch { ResourceType.Stone => "Камень", ResourceType.Iron => "Железная руда", ResourceType.Copper => "Медная руда", ResourceType.Oil => "Нефть", ResourceType.Gas => "Газ", _ => resource.ToString() }}";
            id = building.Id;
        }, refreshResidents: true);
        return id;
    }

    private Guid? PlaceIndustryPowerPlant(RoadCell cell, PowerSource source, double capacity)
    {
        Guid? id = null;
        var world = viewModel.World!;
        viewModel.RunModuleAction(world, "Строительство электростанции", () =>
        {
            var building = new CityBuildingService().Place(world, cell, BuildingKind.Workplace);
            new IndustryService().RegisterPowerPlant(world, building.Id, source, capacity,
                source is PowerSource.Wind or PowerSource.Solar or PowerSource.Hydro ? 0 : 1);
            building.Name = $"{source switch { PowerSource.Gas => "Газовая", PowerSource.Oil => "Нефтяная", PowerSource.Coal => "Угольная", PowerSource.Wind => "Ветровая", PowerSource.Solar => "Солнечная", PowerSource.Hydro => "Гидроэлектростанция", _ => "Электростанция" }} электростанция";
            id = building.Id;
        }, refreshResidents: true);
        return id;
    }

    private void OpenIndustryManager()
    {
        if (!viewModel.EnsureReady("Промышленность и энергетика")) return;
        if (industryWindow != null)
        {
            if (!industryWindow.IsVisible) industryWindow.Show();
            industryWindow.Activate();
            return;
        }
        industryWindow = new IndustryWindow(this, viewModel.World!,
            (resource, output) =>
            {
                industryWindow?.Hide();
                renderer?.SetMapTool(cell =>
                {
                    var id = PlaceIndustryProcessor(cell, resource, output);
                    if (id is Guid created)
                    {
                        renderer?.ClearPaintBrush();
                        industryWindow?.Show();
                        OpenIndustryFacilityCard(created);
                    }
                }, groundPlacement: true);
                viewModel.Status = "Выберите свободную клетку рядом с дорогой для перерабатывающего предприятия.";
            },
            (source, capacity) =>
            {
                industryWindow?.Hide();
                renderer?.SetMapTool(cell =>
                {
                    var id = PlaceIndustryPowerPlant(cell, source, capacity);
                    if (id is Guid created)
                    {
                        renderer?.ClearPaintBrush();
                        industryWindow?.Show();
                        OpenIndustryFacilityCard(created);
                    }
                }, groundPlacement: true);
                viewModel.Status = "Выберите свободную клетку рядом с дорогой для электростанции.";
            },
            OpenIndustryFacilityCard);
        industryWindow.Closed += (_, _) => industryWindow = null;
        industryWindow.Show();
    }

    private void OpenTextileList()
    {
        if (!viewModel.EnsureReady("Текстильные предприятия")) return;
        if (textileList != null)
        {
            if (!textileList.IsVisible) textileList.Show();
            textileList.Activate();
            return;
        }
        textileList = new TextileFactoryListWindow(this, new TextileFactoryListViewModel(viewModel, OpenTextileCard, id =>
        {
            var factory = viewModel.World!.City.Buildings.FirstOrDefault(b => b.Id == id);
            if (factory == null) { viewModel.ReportFailure("Найти фабрику", "Предприятие уже снесено."); return; }
            renderer?.FocusPosition(MapPosition.Center(factory.Cell));
            textileList?.Hide();
            Activate();
        }, id => OpenPersonnel(id)));
        textileList.Closed += (_, _) => textileList = null;
        textileList.Show();
    }

    //открывает окно управления коммерцией
    private void OpenCommerceManager()
    {
        if (!viewModel.EnsureReady("Коммерция")) return;
        if (commerceWindow != null)
        {
            if (!commerceWindow.IsVisible) commerceWindow.Show();
            commerceWindow.Activate();
            return;
        }
        commerceWindow = new CommerceWindow(this, viewModel.World!, type =>
        {
            commerceWindow?.Hide();
            renderer?.SetMapTool(cell =>
            {
                var id = viewModel.PlaceCommerceFacility(cell, type);
                if (id is Guid created)
                {
                    renderer?.ClearPaintBrush();
                    commerceWindow?.Show();
                    OpenCommerceCard(created);
                }
                //если построить не удалось, возвращаем окно управления
                else commerceWindow?.Show();
            }, groundPlacement: true);
            viewModel.Status = "Выберите свободную клетку рядом с дорогой для коммерческого объекта.";
        }, OpenCommerceCard);
        commerceWindow.Closed += (_, _) => commerceWindow = null;
        commerceWindow.Show();
    }

    //открывает карточку коммерческой точки
    private void OpenCommerceCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка коммерческого объекта")) return;
        if (CommerceService.Find(viewModel.World!, id) == null)
        {
            viewModel.ReportFailure("Карточка коммерческого объекта", "Объект уже снесён.");
            return;
        }
        commerceCard?.Close();
        commerceCard = new CommerceCardWindow(this, viewModel, id);
        commerceCard.Closed += (_, _) => commerceCard = null;
        commerceCard.Show();
    }

    //открывает окно управления строительной промышленностью
    private void OpenConstructionManager()
    {
        if (!viewModel.EnsureReady("Строительная промышленность")) return;
        if (constructionWindow != null)
        {
            if (!constructionWindow.IsVisible) constructionWindow.Show();
            constructionWindow.Activate();
            return;
        }
        constructionWindow = new ConstructionWindow(this, viewModel.World!, type =>
        {
            constructionWindow?.Hide();
            renderer?.SetMapTool(cell =>
            {
                var id = viewModel.PlaceConstructionFacility(cell, type);
                if (id is Guid created)
                {
                    renderer?.ClearPaintBrush();
                    constructionWindow?.Show();
                    OpenConstructionFacilityCard(created);
                }
                //если построить не удалось, возвращаем окно управления
                else constructionWindow?.Show();
            }, groundPlacement: true);
            viewModel.Status = "Выберите свободную клетку рядом с дорогой для предприятия стройиндустрии.";
        },
        type => viewModel.CreateConstructionProject(type),
        id => viewModel.CancelConstructionProject(id),
        OpenConstructionFacilityCard);
        constructionWindow.Closed += (_, _) => constructionWindow = null;
        constructionWindow.Show();
    }

    //открывает карточку предприятия строительной промышленности
    private void OpenConstructionFacilityCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка предприятия стройиндустрии")) return;
        if (ConstructionIndustryService.Find(viewModel.World!, id) == null)
        {
            viewModel.ReportFailure("Карточка предприятия", "Предприятие уже снесено.");
            return;
        }
        constructionCard?.Close();
        constructionCard = new ConstructionFacilityCardWindow(this, viewModel, id);
        constructionCard.Closed += (_, _) => constructionCard = null;
        constructionCard.Show();
    }

    private void OpenIndustryFacilityCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка промышленного предприятия")) return;
        var exists = viewModel.World!.City.Industry.Processors.Any(p => p.BuildingId == id) ||
                     viewModel.World.City.Industry.PowerPlants.Any(p => p.BuildingId == id);
        if (!exists)
        {
            viewModel.ReportFailure("Карточка предприятия", "Промышленная специализация больше не существует.");
            return;
        }
        if (industryFacilityCard?.IsVisible == true && industryFacilityCard.Tag is Guid currentId && currentId == id)
        {
            industryFacilityCard.Activate();
            return;
        }
        industryFacilityCard?.Close();
        industryFacilityCard = new IndustryFacilityCardWindow(this, viewModel.World, id) { Tag = id };
        industryFacilityCard.Closed += (_, _) => industryFacilityCard = null;
        industryFacilityCard.Show();
    }

    private void OpenTextileCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка фабрики")) return;
        if (TextileFactoryService.Find(viewModel.World!, id) == null)
        {
            viewModel.ReportFailure("Карточка фабрики", "Предприятие уже снесено.");
            return;
        }
        if (textileCard?.DataContext is TextileFactoryCardViewModel current && current.BuildingId == id)
        {
            textileCard.Activate();
            return;
        }
        textileCard?.Close();
        textileCard = new TextileFactoryCardWindow(this, new TextileFactoryCardViewModel(viewModel, id, org => OpenPersonnel(org)));
        textileCard.Closed += (_, _) => textileCard = null;
        textileCard.Show();
    }

    private MedicalFacilityListWindow? medicalList;
    private MedicalFacilityCardWindow? medicalCard;

    private void OpenMedicalList()
    {
        if (!viewModel.EnsureReady("Медицинские учреждения")) return;
        if (medicalList != null)
        {
            if (!medicalList.IsVisible) medicalList.Show();
            medicalList.Activate();
            return;
        }

        var listVm = new CityFoundation.ViewModels.Healthcare.MedicalFacilityListViewModel(
            viewModel,
            OpenMedicalCard,
            FocusMedicalOnMap,
            null
        );

        medicalList = new MedicalFacilityListWindow(this, listVm);
        medicalList.Closed += (_, _) => medicalList = null;
        medicalList.Show();
    }

    private void FocusMedicalOnMap(Guid id)
    {
        var building = viewModel.World?.City.Buildings.FirstOrDefault(b => b.Id == id);
        if (building != null)
        {
            renderer?.FocusPosition(MapPosition.Center(building.Cell));
            medicalList?.Hide();
            Activate();
        }
    }

    private void OpenMedicalCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка учреждения")) return;

        if (medicalCard?.DataContext is CityFoundation.ViewModels.Healthcare.MedicalFacilityCardViewModel current && current.BuildingId == id)
        {
            medicalCard.Activate();
            return;
        }

        medicalCard?.Close();
        var cardVm = new CityFoundation.ViewModels.Healthcare.MedicalFacilityCardViewModel(viewModel, id, orgId => OpenPersonnel(orgId));
        medicalCard = new MedicalFacilityCardWindow(this, cardVm);
        medicalCard.Closed += (_, _) => medicalCard = null;
        medicalCard.Show();
    }

    private EducationFacilityListWindow? educationList;
    private EducationFacilityCardWindow? educationCard;

    private void OpenEducationList()
    {
        if (!viewModel.EnsureReady("Учебные заведения")) return;
        if (educationList != null)
        {
            if (!educationList.IsVisible) educationList.Show();
            educationList.Activate();
            return;
        }

        var listVm = new CityFoundation.ViewModels.Education.EducationFacilityListViewModel(
            viewModel,
            OpenEducationCard,
            id =>
            {
                var b = viewModel.World?.City.Buildings.FirstOrDefault(x => x.Id == id);
                if (b != null)
                {
                    renderer?.FocusPosition(MapPosition.Center(b.Cell));
                    educationList?.Hide();
                    Activate();
                }
            }
        );

        educationList = new EducationFacilityListWindow(this, listVm);
        educationList.Closed += (_, _) => educationList = null;
        educationList.Show();
    }

    private void OpenEducationCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка учебного заведения")) return;

        if (educationCard?.DataContext is CityFoundation.ViewModels.Education.EducationFacilityCardViewModel current && current.BuildingId == id)
        {
            educationCard.Activate();
            return;
        }

        educationCard?.Close();
        var cardVm = new CityFoundation.ViewModels.Education.EducationFacilityCardViewModel(viewModel, id);

        educationCard = new EducationFacilityCardWindow(this, cardVm);
        educationCard.Closed += (_, _) => educationCard = null;
        educationCard.Show();
    }
    private void OpenFireStationList()
    {
        if (!viewModel.EnsureReady("Пожарные службы")) return;
        if (fireList != null)
        {
            if (!fireList.IsVisible) fireList.Show();
            fireList.Activate();
            return;
        }
        fireList = new FireStationListWindow(this, new FireStationListViewModel(viewModel, OpenFireStationCard, id =>
        {
            var station = viewModel.World!.City.Buildings.FirstOrDefault(b => b.Id == id);
            if (station == null) { viewModel.ReportFailure("Найти часть", "Подразделение уже снесено."); return; }
            renderer?.FocusPosition(MapPosition.Center(station.Cell));
            fireList?.Hide();
            Activate();
        }, id => OpenPersonnel(id)));
        fireList.Closed += (_, _) => fireList = null;
        fireList.Show();
    }

    private void OpenFireStationCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка МЧС")) return;
        if (FireStationService.Find(viewModel.World!, id) == null)
        {
            viewModel.ReportFailure("Карточка МЧС", "Подразделение уже снесено.");
            return;
        }
        if (fireCard?.DataContext is FireStationCardViewModel current && current.BuildingId == id)
        {
            fireCard.Activate();
            return;
        }
        fireCard?.Close();
        fireCard = new FireStationCardWindow(this, new FireStationCardViewModel(viewModel, id, org => OpenPersonnel(org)));
        fireCard.Closed += (_, _) => fireCard = null;
        fireCard.Show();
    }

    private void OpenPoliceFacilityList()
    {
        if (!viewModel.EnsureReady("Полиция и УИС")) return;
        if (policeList != null)
        {
            if (!policeList.IsVisible) policeList.Show();
            policeList.Activate();
            return;
        }
        policeList = new PoliceFacilityListWindow(this, new PoliceFacilityListViewModel(viewModel, OpenPoliceFacilityCard, id =>
        {
            var facility = viewModel.World!.City.Buildings.FirstOrDefault(b => b.Id == id);
            if (facility == null) { viewModel.ReportFailure("Найти подразделение", "Подразделение уже снесено."); return; }
            renderer?.FocusPosition(MapPosition.Center(facility.Cell));
            policeList?.Hide();
            Activate();
        }, id => OpenPersonnel(id)));
        policeList.Closed += (_, _) => policeList = null;
        policeList.Show();
    }

    private void OpenPoliceFacilityCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка полиции / УИС")) return;
        if (PoliceFacilityService.Find(viewModel.World!, id) == null)
        {
            viewModel.ReportFailure("Карточка полиции / УИС", "Подразделение уже снесено.");
            return;
        }
        if (policeCard?.DataContext is PoliceFacilityCardViewModel current && current.BuildingId == id)
        {
            policeCard.Activate();
            return;
        }
        policeCard?.Close();
        policeCard = new PoliceFacilityCardWindow(this, new PoliceFacilityCardViewModel(viewModel, id, org => OpenPersonnel(org)));
        policeCard.Closed += (_, _) => policeCard = null;
        policeCard.Show();
    }

    private void ConfirmBuildingRemoval(RoadCell cell)
    {
        if (!viewModel.EnsureReady("Снос здания")) return;
        var world = viewModel.World!;
        var building = world.City.Buildings.FirstOrDefault(b => b.Cell == cell);
        var impact = building != null
            ? TextileFactoryService.DemolitionImpact(world, building.Id)
              ?? FireStationService.DemolitionImpact(world, building.Id)
              ?? PoliceFacilityService.DemolitionImpact(world, building.Id)
            : null;
        if (building != null && impact != null &&
            MessageBox.Show(this, $"Снести «{building.Name}»?\n\n{impact}", "Снос объекта",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        viewModel.RemoveBuilding(cell);
    }

    private void OpenHousingBrowser()
    {
        if (!viewModel.EnsureReady("Список домов")) return;
        if (housingBrowser != null)
        {
            if (!housingBrowser.IsVisible) housingBrowser.Show();
            housingBrowser.Activate(); return;
        }
        housingBrowser = new HousingBrowserWindow(this, new HousingBrowserViewModel(viewModel, OpenHousingCard, id =>
        {
            var home = viewModel.World?.City.Buildings.FirstOrDefault(b => b.Id == id);
            if (home == null) { viewModel.ReportFailure("Выбор дома", "Дом уже снесён. Обновите список."); return; }
            renderer?.FocusPosition(MapPosition.Center(home.Cell));
            housingBrowser?.Hide();
            Activate();
            OpenHousingCard(id);
        }));
        housingBrowser.Closed += (_, _) => housingBrowser = null;
        housingBrowser.Show();
    }
    private void OpenHousingCard(Guid id)
    {
        if (!viewModel.EnsureReady("Карточка дома")) return;
        housingCard?.Close();
        housingCard = new HousingCardWindow(this, new HousingCardViewModel(viewModel, id));
        housingCard.Show();
    }
    private void LoadingOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    { viewModel.EnsureReady("Действие недоступно"); e.Handled = true; }

    private static string GetCategoryTitle(string tag) => tag switch
    {
        "Roads" => "Дороги",
        "Housing" => "Жильё",
        "Industry" => "Промышленность",
        "Commerce" => "Коммерция",
        "ConstructionIndustry" => "Строительная промышленность",
        "Utilities" => "ЖКХ",
        "Services" => "Службы",
        "Nature" => "Природа",
        "Population" => "Население",
        "Economy" => "Экономика",
        "Transport" => "Наземный, морской и воздушный транспорт",
        "Extraction" => "Добыча ресурсов",
        _ => tag
    };

    private static IEnumerable<string> GetToolsForCategory(string tag) => tag switch
    {
        "Roads" => new[] { "Грунтовая", "Асфальт", "Магистраль", "Мост", "Перекрёсток", "Снести" },
        "Housing" => new[] { "HOME_Detached", "HOME_Apartment", "HOME_HighRise", "HOME_List", "POP_Settle", "BUILD_Erase" },
        "Industry" => new[] { "BUILD_Workplace", "TEXTILE_Build", "TEXTILE_List", "INDUSTRY_Manager", "BUILD_Erase", "BUILD_FactoryWorkshop", "BUILD_AutoPlant" },
        //инструменты раздела коммерции
        "Commerce" => new[] { "COM_Shop", "COM_Cafe", "COM_Gas", "COM_List", "BUILD_Erase" },
        //инструменты раздела строительной промышленности
        "ConstructionIndustry" => new[] { "CON_Cement", "CON_Concrete", "CON_Brick", "CON_Company", "CON_List", "BUILD_Erase" },
        "Utilities" => new[] { "Подстанция", "Водобашня", "Котельная", "Канализация", "Газопровод" },
        "Services" => new[]
        {
            "EDU_School", "EDU_College", "EDU_University", "EDU_List", "MED_Clinic", "MED_Hospital",
            "MED_PrivateHospital", "MED_Center", "MED_List", 
            "FIRE_Post", "FIRE_Station", "FIRE_Center", "FIRE_List",
            "POLICE_Post", "POLICE_Department", "POLICE_Swat", "POLICE_Prison", "POLICE_List",
            "BUILD_Erase"
        },
        "Nature" => new[] {"Парк", "Велодорожка", "Озеленение", "Пруд", "Ель", "Лиственное дерево", "Тополь", "NAT_Resources" },
        "Population" => new[] { "POP_Settle", "POP_Demo", "POP_Personnel" },
        "Transport" => new[] { "BUILD_BusStop", "BUILD_TransitControlCenter", "BUILD_Airport", "BUILD_Seaport", "BUILD_Erase" },
        "Economy" => new[] { "Бюджет", "Налоги"},
        "Extraction" => new[] {"EXT_Iron", "EXT_Oil", "EXT_Copper", "EXT_Wood", "EXT_Gas", "EXT_Open", },

        _ => Array.Empty<string>()
    };

    private void OpenBudget()
    {
        if (!viewModel.EnsureReady("Открытие бюджета"))
            return;

        if (budgetWindow == null)
        {
            budgetWindow = new BudgetWindow(this, viewModel.World!);

            budgetWindow.Closed += (_, _) =>
            {
                budgetWindow = null;
            };

            budgetWindow.Show();
        }
        else
        {
            budgetWindow.Activate();
        }
    }
    private TaxesWindow? taxesWindow;

    private void OpenTaxes()
    {
        if (!viewModel.EnsureReady("Открытие налогов"))
            return;

        if (taxesWindow == null)
        {
            taxesWindow = new TaxesWindow(this, viewModel.World!);

            taxesWindow.Closed += (_, _) =>
            {
                taxesWindow = null;
            };

            taxesWindow.Show();
        }
        else
        {
            taxesWindow.Activate();
        }
    }


    private void OpenExtraction_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.World != null && vm.World.ExtractionSystem != null)
        {
            var extractionVm = new ExtractionViewModel(vm.World.ExtractionSystem, vm.World);
            var window = new ExtractionWindow { DataContext = extractionVm, Owner = this };
            window.Show();
        }
    }
    private void OpenExtractionPanel_Click(object sender, RoutedEventArgs e)
    {
        if (viewModel.World == null || viewModel.World.ExtractionSystem == null)
        {
            viewModel?.ReportFailure("Панель недоступна",
                "Система добычи не инициализирована. Убедитесь, что мир загружен.");
            return;
        }

        var model = new ExtractionViewModel(viewModel.World.ExtractionSystem, viewModel.World);
        var window = new ExtractionWindow { DataContext = model, Owner = this };
        window.Show();
    }
} 

