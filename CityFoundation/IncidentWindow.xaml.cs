using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CityFoundation.Rendering;
using CityFoundation.ViewModels;
using Library.Incidents;
using Library.Models;
using Library.Population;
using Library.Transport;

namespace CityFoundation;

public partial class IncidentWindow : Window
{
    internal enum Scenario { Tornado, FallenTree, Breakdown, Dump, RandomEvents }
    private sealed record IncidentRow(Guid Id, string Label, string Details, string Action, bool CanRestoreTree = false);
    private sealed record VehicleChoiceRow(Guid Id, string Name, bool IsBroken)
    {
        public string Label => IsBroken ? $"{Name} (сломана)" : Name;
    }

    private readonly MainViewModel city;
    private readonly World world;
    private readonly WorldMapRenderer renderer;
    private readonly DispatcherTimer timer;
    private IReadOnlyList<RoadCell> route = Array.Empty<RoadCell>();
    private Scenario? scenario;
    private bool updatingVehicleChoices;

    // Открывает панель инцидентов и запускает обновление списка, пока окно открыто.
    internal IncidentWindow(Window owner, MainViewModel city, WorldMapRenderer renderer)
    {
        InitializeComponent();
        Owner = owner;
        this.city = city;
        this.renderer = renderer;
        world = city.World!;
        var area = SystemParameters.WorkArea;
        Left = Math.Clamp(owner.Left + owner.ActualWidth - Width - 24, area.Left, Math.Max(area.Left, area.Right - Width));
        Top = Math.Clamp(owner.Top + 48, area.Top, Math.Max(area.Top, area.Bottom - 540));
        LocateScenario(null);
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        Closed += (_, _) =>
        {
            timer.Stop();
            renderer.ClearIncidentTool();
            renderer.ClearIncidentVehicleSelection();
        };
    }

    // Переключает раздел, показывает его настройки и сбрасывает предыдущий инструмент карты.
    internal void LocateScenario(Scenario? value)
    {
        renderer.ClearIncidentTool();
        scenario = value;
        if (value != Scenario.Breakdown)
        {
            VehicleChoice.ItemsSource = null;
            FollowVehicle.IsChecked = false;
            FollowVehicle.IsEnabled = BreakVehicleButton.IsEnabled = false;
            renderer.ClearIncidentVehicleSelection();
        }
        route = Array.Empty<RoadCell>();
        ScenarioIcon.Data = IconFor(value);
        ScenarioTitle.Text = value switch
        {
            Scenario.Tornado => "Торнадо",
            Scenario.FallenTree => "Упавшее дерево",
            Scenario.Breakdown => "Поломка машины",
            Scenario.Dump => "Свалка",
            Scenario.RandomEvents => "Случайные события",
            _ => "Управление инцидентами"
        };
        Instructions.Text = value switch
        {
            Scenario.Tornado => $"Диаметр 1–{IncidentService.MaxDiameter} кл., скорость {IncidentService.MinSpeedKmH}–{IncidentService.MaxSpeedKmH} км/ч.",
            Scenario.FallenTree => "Выберите посаженное дерево. Если рядом несколько дорог, затем выберите, какую перекрыть.",
            Scenario.Breakdown => "Выберите автомобиль или автобус. При выборе в списке камера переместится к нему.",
            Scenario.Dump => $"Укажите радиус 1–{IncidentService.MaxDumpRadius} кл. и выберите свободное место на карте.",
            Scenario.RandomEvents => "Шанс разыгрывается раз в игровой день. События могут начаться в любое время суток. Поломка ждёт, пока на дороге появится исправная машина.",
            _ => "Выберите активный инцидент, чтобы найти его на карте или устранить."
        };
        TornadoControls.Visibility = value == Scenario.Tornado ? Visibility.Visible : Visibility.Collapsed;
        DumpControls.Visibility = value == Scenario.Dump ? Visibility.Visible : Visibility.Collapsed;
        VehicleControls.Visibility = value == Scenario.Breakdown ? Visibility.Visible : Visibility.Collapsed;
        RandomEventControls.Visibility = value == Scenario.RandomEvents ? Visibility.Visible : Visibility.Collapsed;
        ActiveIncidentControls.Visibility = value == Scenario.RandomEvents ? Visibility.Collapsed : Visibility.Visible;
        if (value == Scenario.RandomEvents) LoadRandomEventRules();
        SelectTargetButton.Visibility = value is Scenario.FallenTree or Scenario.Breakdown or Scenario.Dump
            ? Visibility.Visible : Visibility.Collapsed;
        StartButton.IsEnabled = false;
        Feedback.Text = "";
        Refresh();
    }

    // Включает кисть для маршрута торнадо и разрешает запуск после выбора нескольких клеток.
    private void DrawRoute_Click(object sender, RoutedEventArgs e)
    {
        if (!Ready() || !TryRead(Diameter, "Диаметр", 1, IncidentService.MaxDiameter, out int diameter)) return;
        route = Array.Empty<RoadCell>();
        StartButton.IsEnabled = false;
        Feedback.Text = "Зажмите ЛКМ и проведите кистью по карте. Отпустите кнопку, чтобы закончить.";
        renderer.SetIncidentBrush(diameter, cells =>
        {
            route = cells;
            StartButton.IsEnabled = route.Count >= 2;
            Feedback.Text = StartButton.IsEnabled ? $"Маршрут готов. Точек: {route.Count}." : "Проведите кистью по нескольким клеткам.";
        });
    }

    // Проверяет диаметр и скорость, затем запускает торнадо по нарисованному маршруту.
    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!Ready() || !TryRead(Diameter, "Диаметр", 1, IncidentService.MaxDiameter, out int diameter) ||
            !TryRead(Speed, "Скорость", IncidentService.MinSpeedKmH, IncidentService.MaxSpeedKmH, out int speed)) return;
        string message = world.Clock.IsPaused ? "Торнадо запущен. Для движения снимите паузу." : "Торнадо запущен.";
        if (!Apply(() => IncidentService.StartTornado(world, route, diameter, speed).Id, message)) return;
        route = Array.Empty<RoadCell>();
        StartButton.IsEnabled = false;
    }

    // Включает выбор на карте для текущего сценария: дерева, машины или клетки под свалку.
    private void SelectTarget_Click(object sender, RoutedEventArgs e)
    {
        if (!Ready()) return;
        switch (scenario)
        {
            case Scenario.FallenTree:
                Feedback.Text = "Щёлкните по дереву в соседней с дорогой клетке.";
                renderer.SetIncidentTreePicker(SelectTree);
                break;
            case Scenario.Breakdown:
                Feedback.Text = "Щёлкните по машине или подписи над ней.";
                renderer.SetIncidentVehiclePicker(id =>
                    Apply(() => IncidentService.BreakVehicle(world, id).Id, "Машина остановлена."));
                break;
            case Scenario.Dump:
                if (!TryRead(Radius, "Радиус", 1, IncidentService.MaxDumpRadius, out int radius)) return;
                Feedback.Text = "Щёлкните по свободной клетке. Контур показывает радиус запаха.";
                renderer.SetIncidentCellPicker(radius, cell =>
                    Apply(() => IncidentService.PlaceDump(world, cell, radius).Id, "Свалка размещена."));
                break;
        }
    }

    // Проверяет соседние дороги и даёт выбрать, какую из них должно перекрыть дерево.
    private void SelectTree(Guid id)
    {
        if (!Ready()) return;
        var tree = world.PlacedTrees.Find(item => item.Id == id);
        if (tree is null) return;
        var roads = RoadNetwork.AdjacentCells(new(tree.X, tree.Y))
            .Where(cell => world.RoadNetwork.Roads.ContainsKey(cell) && !world.RoadNetwork.IsClosedToVehicles(cell)).ToArray();
        if (roads.Length <= 1)
            Apply(() => IncidentService.FallTree(world, id).Id, "Дерево перекрыло дорогу.");
        else
        {
            Feedback.Text = "Выберите одну из выделенных соседних дорог.";
            renderer.SetIncidentCellPicker(0, cell =>
            {
                if (roads.Contains(cell)) Apply(() => IncidentService.FallTree(world, id, cell).Id, "Дерево перекрыло дорогу.");
                else Feedback.Text = "Щёлкните по одной из выделенных дорог.";
            }, roads);
        }
    }

    // Создаёт поломку для машины, выбранной в списке.
    private void BreakSelected_Click(object sender, RoutedEventArgs e)
    {
        if (VehicleChoice.SelectedItem is VehicleChoiceRow { IsBroken: false } vehicle)
            Apply(() => IncidentService.BreakVehicle(world, vehicle.Id).Id, "Машина остановлена.");
        else Feedback.Text = "Выберите машину в списке или на карте.";
    }

    // Переводит камеру к выбранной машине и обновляет доступные кнопки.
    private void VehicleChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updatingVehicleChoices || scenario != Scenario.Breakdown) return;
        var selected = VehicleChoice.SelectedItem as VehicleChoiceRow;
        UpdateVehicleButtons(selected);
        renderer.SelectIncidentVehicle(selected?.Id, FollowVehicle.IsChecked == true);
    }

    // Включает или выключает слежение камеры за выбранной машиной.
    private void FollowVehicle_Changed(object sender, RoutedEventArgs e)
    {
        if (scenario != Scenario.Breakdown) return;
        if (FollowVehicle.IsChecked == true && VehicleChoice.SelectedItem is VehicleChoiceRow selected)
            renderer.SelectIncidentVehicle(selected.Id, follow: true);
        else renderer.StopIncidentVehicleFollow();
    }

    // Разрешает слежение при выбранной машине и отключает повторную поломку.
    private void UpdateVehicleButtons(VehicleChoiceRow? selected)
    {
        FollowVehicle.IsEnabled = selected != null;
        BreakVehicleButton.IsEnabled = selected is { IsBroken: false };
        if (selected == null) FollowVehicle.IsChecked = false;
    }

    // По Escape отменяет текущий выбор на карте и оставляет пользователя в том же разделе.
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || VehicleChoice.IsDropDownOpen) return;
        LocateScenario(scenario);
        e.Handled = true;
    }

    // Выполняет действие с картой и показывает результат или причину ошибки в окне.
    private bool Apply(Func<Guid> action, string feedback)
    {
        if (!Ready()) return false;
        try
        {
            Guid id = action();
            renderer.ClearIncidentTool();
            renderer.RefreshNatureObjects();
            city.RefreshAfterIncident();
            Refresh(id);
            Feedback.Text = feedback;
            return true;
        }
        catch (InvalidOperationException ex) { Feedback.Text = ex.Message; return false; }
    }

    // Устраняет выбранный активный инцидент и обновляет карту и список.
    private void Resolve_Click(object sender, RoutedEventArgs e)
    {
        if (!Ready() || ActiveList.SelectedItem is not IncidentRow row) return;
        if (IncidentService.Resolve(world, row.Id)) Feedback.Text = "Инцидент устранён.";
        else Feedback.Text = "Инцидент уже завершился.";
        city.RefreshAfterIncident();
        Refresh();
    }

    // Запускает общее восстановление после торнадо и сообщает, были ли изменения.
    private void RestoreTornadoAftermath_Click(object sender, RoutedEventArgs e)
    {
        if (!Ready()) return;
        if (TornadoAftermath.RestoreAll(world))
        {
            city.RefreshAfterIncident();
            Feedback.Text = "Последствия торнадо устранены.";
        }
        else Feedback.Text = "Последствий торнадо для восстановления нет.";
        Refresh();
    }

    // Возвращает дерево с дороги на исходное место и обновляет карту после открытия проезда.
    private void RestoreTree_Click(object sender, RoutedEventArgs e)
    {
        if (!Ready() || ActiveList.SelectedItem is not IncidentRow { CanRestoreTree: true } row) return;
        try
        {
            IncidentService.RestoreFallenTree(world, row.Id);
            renderer.RefreshNatureObjects();
            city.RefreshAfterIncident();
            Refresh();
            Feedback.Text = "Дерево возвращено. Проезд открыт.";
        }
        catch (InvalidOperationException ex) { Feedback.Text = $"Дерево нельзя вернуть. {ex.Message}"; }
    }

    // Находит положение выбранного инцидента и переводит к нему камеру.
    private void Focus_Click(object sender, RoutedEventArgs e)
    {
        if (!Ready() || ActiveList.SelectedItem is not IncidentRow row) return;
        var state = world.City.Incidents;
        MapPosition? position = state.Tornadoes.Find(item => item.Id == row.Id)?.Position;
        if (state.FallenTrees.Find(item => item.Id == row.Id) is { } tree) position = MapPosition.Center(tree.Road);
        if (state.Dumps.Find(item => item.Id == row.Id) is { } dump) position = MapPosition.Center(dump.Cell);
        if (state.Breakdowns.Find(item => item.Id == row.Id) is { } failure)
            position = world.City.Vehicles.Find(vehicle => vehicle.Id == failure.VehicleId)?.Position;
        if (position is { } target) renderer.FocusPosition(target);
    }

    // Открывает подробности выбранного на карте инцидента и переключается в раздел торнадо при необходимости.
    internal void SelectIncident(Guid id)
    {
        if (scenario != Scenario.Tornado && world.City.Incidents.Tornadoes.Exists(tornado => tornado.Id == id))
            LocateScenario(Scenario.Tornado);
        else if (scenario == Scenario.RandomEvents)
            LocateScenario(null);
        Refresh(id);
    }

    // Обновляет список, сведения об инцидентах и список машин по текущему состоянию города.
    private void Refresh(Guid? selectId = null)
    {
        if (!city.IsReady || !ReferenceEquals(city.World, world) || scenario == Scenario.RandomEvents) return;
        var state = world.City.Incidents;
        RestoreTornadoAftermath.IsEnabled = state.Tornadoes.Count == 0;
        if (scenario == Scenario.Breakdown)
        {
            var vehicles = world.City.Vehicles.Where(IncidentService.CanBreakVehicle)
                .Select(vehicle => new VehicleChoiceRow(vehicle.Id, VehicleLabel(vehicle), state.IsBroken(vehicle.Id))).ToArray();
            if (VehicleChoice.ItemsSource is not IEnumerable<VehicleChoiceRow> previousVehicles || !previousVehicles.SequenceEqual(vehicles))
            {
                var previousVehicle = VehicleChoice.SelectedItem as VehicleChoiceRow;
                var selected = vehicles.FirstOrDefault(vehicle => vehicle.Id == previousVehicle?.Id);
                updatingVehicleChoices = true;
                VehicleChoice.ItemsSource = vehicles;
                VehicleChoice.SelectedItem = selected;
                updatingVehicleChoices = false;
                UpdateVehicleButtons(selected);
                if (previousVehicle != null && selected == null) renderer.SelectIncidentVehicle(null, follow: false);
                renderer.SetIncidentVehicleLabels(vehicles.Where(vehicle => !vehicle.IsBroken).ToDictionary(
                    vehicle => vehicle.Id, vehicle => vehicle.Name.Split(" · ", 2)[^1]));
            }
        }
        var rows = new List<IncidentRow>();
        foreach (var item in state.Tornadoes)
            rows.Add(new(item.Id, "Торнадо",
                "Торнадо валит деревья и повреждает здания с износом в пределах воронки. Голая земля остаётся в полосе вдвое уже. Остановка сохраняет последствия.\n\n" +
                $"Диаметр — {item.Diameter} кл.\nСкорость — {item.SpeedKmH:0.#} км/ч\n" +
                $"Износ за проход — до {item.WearDamage:0.#} п. п.\n" +
                $"Точка маршрута — {item.NextPoint} из {item.Route.Count}\nТекущая клетка — {PositionCell(item.Position)}\n" +
                $"Повреждено зданий — {item.DamagedBuildings.Count}\nНачало движения — {IncidentTime(item.StartedAt)}",
                "Остановить"));
        foreach (var item in state.FallenTrees)
        {
            string species = item.Type switch
            {
                TreeModelType.Spruce => "Ель",
                TreeModelType.Deciduous => "Лиственное дерево",
                TreeModelType.Poplar => "Тополь",
                _ => "Не указана"
            };
            rows.Add(new(item.Id, "Упавшее дерево",
                "Дерево упало на дорогу. Машины и автобусы ждут или ищут объезд. Пешеходы могут пройти.\n\n" +
                $"Порода — {species}\nИсходная клетка — {item.Source.X}, {item.Source.Y}\n" +
                $"Перекрытая клетка — {item.Road.X}, {item.Road.Y}\nВремя падения — {IncidentTime(item.StartedAt)}\nСостояние — проезд перекрыт",
                "Убрать дерево", CanRestoreTree: true));
        }
        foreach (var item in state.Breakdowns)
        {
            var vehicle = world.City.Vehicles.Find(v => v.Id == item.VehicleId);
            if (vehicle == null) continue;
            string label = VehicleLabel(vehicle);
            string location = vehicle.IsOnRoad ? "на дороге" : "на стоянке";
            rows.Add(new(item.Id, label,
                $"Машина остановлена до ремонта. Другие машины могут проехать мимо. В радиусе {IncidentService.BreakdownRadius} кл. " +
                $"их скорость снижается в {IncidentService.BreakdownSlowdown} раза.\n\n" +
                $"Транспорт — {label}\nМесто остановки — {PositionCell(vehicle.Position)}, {location}\n" +
                $"Время поломки — {IncidentTime(item.StartedAt)}\nСостояние — ожидает ремонта",
                "Починить"));
        }
        foreach (var item in state.Dumps)
        {
            int homes = world.City.Buildings.Count(b => b.Kind == BuildingKind.Home && item.Affects(b.Cell));
            rows.Add(new(item.Id, "Свалка",
                "Неприятный запах мешает заселению домов поблизости. Уборка снимает действие этой свалки.\n\n" +
                $"Клетка — {item.Cell.X}, {item.Cell.Y}\nРадиус запаха — {item.Radius} кл.\n" +
                $"Домов в зоне запаха — {homes}\nПоявилась — {IncidentTime(item.StartedAt)}",
                "Очистить"));
        }
        var selectedId = selectId ?? (ActiveList.SelectedItem as IncidentRow)?.Id;
        if (ActiveList.ItemsSource is not IEnumerable<IncidentRow> previous || !previous.SequenceEqual(rows))
            ActiveList.ItemsSource = rows;
        ActiveList.SelectedItem = ActiveList.Items.OfType<IncidentRow>().FirstOrDefault(row => row.Id == selectedId);
        EmptyMessage.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Переводит позицию объекта в координаты клетки для карточки.
    private static string PositionCell(MapPosition position) =>
        $"{Math.Floor(position.X):0}, {Math.Floor(position.Y):0}";

    // Показывает время начала инцидента в игровом календаре, если оно записано.
    private static string IncidentTime(DateTime? time) => time?.ToString("dd.MM.yyyy HH:mm") ?? "Не указано";

    // Подбирает понятное имя машины для списка и подписи на карте.
    private string VehicleLabel(Vehicle vehicle)
    {
        var owner = world.City.Residents.Find(person => person.Id == vehicle.OwnerResidentId);
        if (owner != null) return $"Автомобиль · {owner.Name}";
        var line = world.City.BusLines.Find(item => item.Id == vehicle.TransitLineId);
        if (line != null) return $"Автобус · {line.Name}";
        return vehicle.Kind == VehicleKind.Ambulance ? "Скорая помощь" : "Машина без владельца";
    }

    // Показывает описание выбранной записи и включает подходящие для неё действия.
    private void ActiveList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var row = ActiveList.SelectedItem as IncidentRow;
        ResolveButton.IsEnabled = FocusButton.IsEnabled = row != null;
        ResolveButton.Content = row?.Action ?? "Устранить";
        RestoreTreeButton.Visibility = row?.CanRestoreTree == true ? Visibility.Visible : Visibility.Collapsed;
        Details.Text = row?.Details ?? "";
    }

    // Проверяет, что окно относится к текущему загруженному городу.
    private bool Ready()
    {
        if (city.IsReady && ReferenceEquals(city.World, world)) return true;
        Feedback.Text = "Дождитесь подготовки города.";
        return false;
    }

    // Проверяет целое число в поле и подсказывает пользователю допустимый диапазон.
    private bool TryRead(TextBox input, string name, int min, int max, out int value)
    {
        if (int.TryParse(input.Text, out value) && value >= min && value <= max) return true;
        Feedback.Text = $"{name}: введите целое число от {min} до {max}.";
        input.Focus();
        return false;
    }
}
