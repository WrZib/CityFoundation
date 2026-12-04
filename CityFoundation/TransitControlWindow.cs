using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Library.Population;
using Library.Transport;
using CityFoundation.ViewModels;

namespace CityFoundation;

public sealed class TransitControlWindow : Window
{
    private readonly MainViewModel main;
    private readonly Library.Models.World world;
    private readonly Guid controlBuildingId;
    private readonly ObservableCollection<StopDraft> routeStops = new();
    private readonly ObservableCollection<RouteRow> routes = new();
    private readonly ComboBox stopPicker = new();
    private readonly DataGrid stopGrid = new();
    private readonly DataGrid routeGrid = new();
    private readonly TextBox nameBox = new() { Text = "Новый маршрут", Width = 180, Margin = new Thickness(4) };
    private readonly TextBox startTime = new() { Text = "06:00", Width = 80, MaxLength = 5, Margin = new Thickness(4) };
    private readonly TextBox dwellBox = new() { Text = "2", Width = 55, Margin = new Thickness(4) };
    private readonly TextBlock notice = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4), Foreground = Brushes.LightGray };

    public TransitControlWindow(Window owner, MainViewModel main, Guid controlBuildingId)
    {
        this.main = main; world = main.World ?? throw new InvalidOperationException("Мир ещё не загружен.");
        this.controlBuildingId = controlBuildingId;
        Title = "Управление общественным транспортом"; Width = 900; Height = 680; MinWidth = 760; MinHeight = 560;
        Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(14, 19, 27)); Foreground = new SolidColorBrush(Color.FromRgb(230, 234, 240));
        Content = BuildContent();
        main.CityChanged += RefreshFromCity;
        Closed += (_, _) => main.CityChanged -= RefreshFromCity;
        RefreshFromCity();
    }

    public void RefreshFromCity()
    {
        if (!ReferenceEquals(main.World, world) || world.City.Buildings.All(b => b.Id != controlBuildingId)) { Close(); return; }
        var priorStop = (stopPicker.SelectedItem as StopOption)?.Id;
        stopPicker.ItemsSource = world.City.Buildings.Where(b => b.Kind == BuildingKind.BusStop)
            .Select(b => new StopOption(b.Id, b.Name)).ToArray();
        stopPicker.SelectedItem = stopPicker.Items.Cast<StopOption>().FirstOrDefault(s => s.Id == priorStop) ?? stopPicker.Items.Cast<StopOption>().FirstOrDefault();
        routes.Clear();
        foreach (var line in world.City.BusLines.Where(l => l.UsesDailySchedule).OrderBy(l => l.Name))
        {
            var stops = line.StopBuildingIds.Select(id => world.City.Buildings.FirstOrDefault(b => b.Id == id)?.Name ?? "остановка удалена");
            routes.Add(new RouteRow(line.Name, line.StartTime.ToString(@"hh\:mm"), string.Join(" → ", stops),
                line.NextDepartureAt?.ToString("dd.MM HH:mm") ?? "в пути", line.Problem));
        }
        routeGrid.ItemsSource = routes;
        notice.Text = stopPicker.Items.Count < 2
            ? "Постройте минимум две автобусные остановки у соединённых дорог, затем добавьте их в нужном порядке."
            : $"Игровое время {world.Clock.Now:dd.MM.yyyy HH:mm}. Автобус отправится в начале рейса, проходит остановки по порядку, затем возвращается по маршруту на следующий день.";
    }

    private UIElement BuildContent()
    {
        var root = new DockPanel { Margin = new Thickness(16) };
        var title = new TextBlock { Text = "Управление автобусными маршрутами", FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 0, 0, 10) };
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        var editor = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 4, 4, 10) };
        editor.Children.Add(new TextBlock { Text = "Маршрут", VerticalAlignment = VerticalAlignment.Center }); editor.Children.Add(nameBox);
        editor.Children.Add(new TextBlock { Text = "Начало дня", VerticalAlignment = VerticalAlignment.Center }); editor.Children.Add(startTime);
        editor.Children.Add(new TextBlock { Text = "Остановка", VerticalAlignment = VerticalAlignment.Center });
        stopPicker.Width = 175; stopPicker.Margin = new Thickness(4); stopPicker.DisplayMemberPath = "Name"; stopPicker.SelectedValuePath = "Id";
        editor.Children.Add(stopPicker);
        editor.Children.Add(new TextBlock { Text = "Стоянка, мин", VerticalAlignment = VerticalAlignment.Center }); editor.Children.Add(dwellBox);
        var add = new Button { Content = "Добавить остановку", Margin = new Thickness(4), Padding = new Thickness(8, 4, 8, 4) };
        add.Click += (_, _) => AddStop(); editor.Children.Add(add);
        DockPanel.SetDock(editor, Dock.Top); root.Children.Add(editor);

        stopGrid.AutoGenerateColumns = false; stopGrid.CanUserAddRows = false; stopGrid.Height = 205; stopGrid.Margin = new Thickness(4);
        stopGrid.ItemsSource = routeStops; stopGrid.Columns.Add(new DataGridTextColumn { Header = "Порядок", Binding = new Binding(nameof(StopDraft.Index)), IsReadOnly = true, Width = 75 });
        stopGrid.Columns.Add(new DataGridTextColumn { Header = "Остановка", Binding = new Binding(nameof(StopDraft.Name)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        stopGrid.Columns.Add(new DataGridTextColumn { Header = "Стоянка (мин)", Binding = new Binding(nameof(StopDraft.DwellMinutes)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 140 });
        var rowButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4) };
        var up = new Button { Content = "↑", Width = 44, Margin = new Thickness(2) }; up.Click += (_, _) => MoveStop(-1);
        var down = new Button { Content = "↓", Width = 44, Margin = new Thickness(2) }; down.Click += (_, _) => MoveStop(1);
        var remove = new Button { Content = "Убрать", Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3) }; remove.Click += (_, _) => { if (stopGrid.SelectedItem is StopDraft row) routeStops.Remove(row); Renumber(); };
        rowButtons.Children.Add(up); rowButtons.Children.Add(down); rowButtons.Children.Add(remove);
        var create = new Button { Content = "Создать маршрут и автобус", Margin = new Thickness(4), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left };
        create.Click += (_, _) => CreateRoute();
        var editorPanel = new StackPanel(); editorPanel.Children.Add(new TextBlock { Text = "Последовательность остановок", FontSize = 17, Margin = new Thickness(4) });
        editorPanel.Children.Add(stopGrid); editorPanel.Children.Add(rowButtons); editorPanel.Children.Add(create); editorPanel.Children.Add(notice);
        DockPanel.SetDock(editorPanel, Dock.Top); root.Children.Add(editorPanel);

        var listPanel = new StackPanel { Margin = new Thickness(4, 14, 4, 4) };
        listPanel.Children.Add(new TextBlock { Text = "Действующие маршруты", FontSize = 17, Margin = new Thickness(0, 0, 0, 8) });
        routeGrid.AutoGenerateColumns = false; routeGrid.IsReadOnly = true; routeGrid.CanUserAddRows = false;
        routeGrid.Columns.Add(new DataGridTextColumn { Header = "Маршрут", Binding = new Binding(nameof(RouteRow.Name)), Width = 150 });
        routeGrid.Columns.Add(new DataGridTextColumn { Header = "Старт", Binding = new Binding(nameof(RouteRow.Start)), Width = 70 });
        routeGrid.Columns.Add(new DataGridTextColumn { Header = "Остановки", Binding = new Binding(nameof(RouteRow.Stops)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        routeGrid.Columns.Add(new DataGridTextColumn { Header = "Следующий рейс", Binding = new Binding(nameof(RouteRow.Next)), Width = 120 });
        routeGrid.Columns.Add(new DataGridTextColumn { Header = "Состояние", Binding = new Binding(nameof(RouteRow.Problem)), Width = 150 });
        listPanel.Children.Add(routeGrid); root.Children.Add(listPanel);
        return root;
    }

    private void AddStop()
    {
        if (stopPicker.SelectedValue is not Guid id || routeStops.Any(s => s.Id == id)) return;
        if (!int.TryParse(dwellBox.Text, out int dwell) || dwell is < 0 or > 240)
        { main.Notifications.Warning("Время стоянки", "Укажите целое число от 0 до 240 минут."); return; }
        var stop = world.City.Buildings.First(b => b.Id == id);
        routeStops.Add(new StopDraft(id, stop.Name, routeStops.Count + 1, dwell));
    }
    private void MoveStop(int offset)
    {
        if (stopGrid.SelectedItem is not StopDraft row) return;
        int index = routeStops.IndexOf(row), target = index + offset;
        if (target < 0 || target >= routeStops.Count) return;
        routeStops.Move(index, target); Renumber(); stopGrid.SelectedItem = row;
    }
    private void Renumber() { for (int i = 0; i < routeStops.Count; i++) routeStops[i].Index = i + 1; }
    private void CreateRoute()
    {
        stopGrid.CommitEdit(DataGridEditingUnit.Cell, true); stopGrid.CommitEdit(DataGridEditingUnit.Row, true);
        if (!TimeSpan.TryParseExact(startTime.Text.Trim(), "hh\\:mm", CultureInfo.InvariantCulture, out var time))
        { main.Notifications.Warning("Начало рейса", "Введите время в формате чч:мм."); return; }
        Guid? created = null;
        main.RunModuleAction(world, "Создание автобусного маршрута", () => created = TransitService.CreateScheduledLine(world, nameBox.Text,
            routeStops.Select(s => (s.Id, s.DwellMinutes)).ToArray(), time).Id, true);
        if (created is not null) routeStops.Clear();
        RefreshFromCity();
    }

    private sealed record StopOption(Guid Id, string Name);
    private sealed class StopDraft(Guid id, string name, int index, int dwellMinutes) : INotifyPropertyChanged
    {
        private int order = index, dwell = dwellMinutes;
        public Guid Id { get; } = id;
        public string Name { get; } = name;
        public int Index { get => order; set { order = value; PropertyChanged?.Invoke(this, new(nameof(Index))); } }
        public int DwellMinutes { get => dwell; set { dwell = value; PropertyChanged?.Invoke(this, new(nameof(DwellMinutes))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    private sealed record RouteRow(string Name, string Start, string Stops, string Next, string Problem);
}
