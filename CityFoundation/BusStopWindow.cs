using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Library.Models;
using Library.Population;
using Library.Transport;
using CityFoundation.ViewModels;

namespace CityFoundation;

public sealed class BusStopWindow : Window
{
    private readonly MainViewModel main;
    private readonly World world;
    private readonly Guid stopId;
    private readonly ComboBox residentPicker = new(), linePicker = new(), destinationPicker = new();
    private readonly DatePicker boardDate = new() { Margin = new Thickness(3) };
    private readonly TextBox boardTime = new() { Text = "08:00", Width = 72, Margin = new Thickness(3), MaxLength = 5 };
    private readonly DataGrid arrivalGrid = new(), bookingGrid = new();
    private readonly ObservableCollection<ArrivalRow> arrivals = new();
    private readonly ObservableCollection<BookingRow> bookings = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4), Foreground = Brushes.LightGray };

    public BusStopWindow(Window owner, MainViewModel main, Guid stopId)
    {
        this.main = main; world = main.World ?? throw new InvalidOperationException("Мир ещё не загружен."); this.stopId = stopId;
        Title = "Автобусная остановка"; Width = 850; Height = 650; MinWidth = 720; MinHeight = 540;
        Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(14, 19, 27)); Foreground = new SolidColorBrush(Color.FromRgb(230, 234, 240));
        Content = BuildContent();
        boardDate.SelectedDate = world.Clock.Now.Date; boardDate.DisplayDateStart = world.Clock.Now.Date;
        main.CityChanged += RefreshFromCity; Closed += (_, _) => main.CityChanged -= RefreshFromCity;
        RefreshFromCity();
    }

    public void RefreshFromCity()
    {
        if (!ReferenceEquals(main.World, world)) { Close(); return; }
        var stop = world.City.Buildings.FirstOrDefault(b => b.Id == stopId && b.Kind == BuildingKind.BusStop);
        if (stop is null) { Close(); return; }
        Title = stop.Name;
        var lines = world.City.BusLines.Where(l => l.UsesDailySchedule && l.StopBuildingIds.Contains(stopId)).ToArray();
        var oldLine = (linePicker.SelectedItem as LineOption)?.Id;
        linePicker.ItemsSource = lines.Select(l => new LineOption(l.Id, l.Name)).ToArray();
        linePicker.SelectedItem = linePicker.Items.Cast<LineOption>().FirstOrDefault(l => l.Id == oldLine) ?? linePicker.Items.Cast<LineOption>().FirstOrDefault();
        RefreshDestinations();

        var reserved = world.City.BusBookings.Where(b => b.Status is BusBookingStatus.Scheduled or BusBookingStatus.WalkingToStop or BusBookingStatus.WaitingAtStop or BusBookingStatus.Onboard)
            .Select(b => b.ResidentId).ToHashSet();
        var homes = world.City.Households.ToDictionary(h => h.Id, h => h.HomeId);
        var residents = world.City.Residents.Where(r => r.IsAlive && r.CurrentScheduledTripId == null && r.CurrentBusBookingId == null && !reserved.Contains(r.Id) &&
            homes.TryGetValue(r.HouseholdId, out var homeId) && homeId is Guid hid && CityBuildingService.Find(world, hid) is { } home &&
            new RoutePlanner().Find(world, home.Entrance, stop.Entrance, TravelMode.Pedestrian).Cells.Count > 0)
            .OrderBy(r => r.Name).Select(r => new ResidentOption(r.Id, $"{r.Name}, {r.AgeAt(world.Clock.Now)} лет")).ToArray();
        var priorResident = (residentPicker.SelectedItem as ResidentOption)?.Id;
        residentPicker.ItemsSource = residents; residentPicker.SelectedItem = residents.FirstOrDefault(r => r.Id == priorResident) ?? residents.FirstOrDefault();

        arrivals.Clear();
        foreach (var bus in TransitService.UpcomingAtStop(world, stopId))
            arrivals.Add(new ArrivalRow(bus.LineName, bus.At.ToString("dd.MM.yyyy HH:mm"), $"{bus.PassengerCount}/{TransitService.BusCapacity}", bus.State));
        bookingGrid.ItemsSource = bookings; bookings.Clear();
        foreach (var booking in world.City.BusBookings.Where(b => b.BoardingStopId == stopId && b.Status is not (BusBookingStatus.Arrived or BusBookingStatus.Cancelled))
                     .OrderBy(b => b.BoardAt))
        {
            var person = world.City.Residents.FirstOrDefault(p => p.Id == booking.ResidentId);
            var target = world.City.Buildings.FirstOrDefault(b => b.Id == booking.DestinationStopId);
            bookings.Add(new BookingRow(person?.Name ?? "—", target?.Name ?? "—", booking.BoardAt.ToString("dd.MM HH:mm"), StatusTitle(booking.Status)));
        }
        status.Text = lines.Length == 0 ? "На этой остановке пока нет автобусов. Создайте маршрут в здании управления общественного транспорта." :
            $"Игровое время {world.Clock.Now:dd.MM.yyyy HH:mm}. Укажите время прибытия автобуса: житель заранее выйдет из дома с учётом длины пешего пути и будет ждать выбранный маршрут.";
    }

    private UIElement BuildContent()
    {
        var root = new DockPanel { Margin = new Thickness(16) };
        var title = new TextBlock { Text = "Автобусная остановка", FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 0, 4, 12) };
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = "Ближайшие автобусы", FontSize = 17, Margin = new Thickness(4) });
        arrivalGrid.AutoGenerateColumns = false; arrivalGrid.IsReadOnly = true; arrivalGrid.CanUserAddRows = false; arrivalGrid.Height = 120; arrivalGrid.Margin = new Thickness(4);
        arrivalGrid.Columns.Add(new DataGridTextColumn { Header = "Маршрут", Binding = new Binding(nameof(ArrivalRow.Line)), Width = 180 });
        arrivalGrid.Columns.Add(new DataGridTextColumn { Header = "Ожидаемое время", Binding = new Binding(nameof(ArrivalRow.At)), Width = 155 });
        arrivalGrid.Columns.Add(new DataGridTextColumn { Header = "Пассажиры", Binding = new Binding(nameof(ArrivalRow.Load)), Width = 100 });
        arrivalGrid.Columns.Add(new DataGridTextColumn { Header = "Состояние", Binding = new Binding(nameof(ArrivalRow.State)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        arrivalGrid.ItemsSource = arrivals; top.Children.Add(arrivalGrid);
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

        var form = new StackPanel { Margin = new Thickness(4, 10, 4, 10) };
        form.Children.Add(new TextBlock { Text = "Назначить поездку жителю", FontSize = 17, Margin = new Thickness(0, 0, 0, 5) });
        var row = new WrapPanel();
        AddField(row, "Житель", residentPicker, 190); AddField(row, "Маршрут", linePicker, 150);
        AddField(row, "День посадки", boardDate, 155); AddField(row, "Время посадки", boardTime, 75); AddField(row, "Выйдет на", destinationPicker, 170);
        residentPicker.DisplayMemberPath = "Name"; residentPicker.SelectedValuePath = "Id";
        linePicker.DisplayMemberPath = "Name"; linePicker.SelectedValuePath = "Id"; linePicker.SelectionChanged += (_, _) => RefreshDestinations();
        destinationPicker.DisplayMemberPath = "Name"; destinationPicker.SelectedValuePath = "Id";
        form.Children.Add(row);
        var submit = new Button { Content = "Назначить поездку", Width = 155, Margin = new Thickness(3), Padding = new Thickness(8, 5, 8, 5), HorizontalAlignment = HorizontalAlignment.Left };
        submit.Click += (_, _) => Schedule(); form.Children.Add(submit); form.Children.Add(status);
        DockPanel.SetDock(form, Dock.Top); root.Children.Add(form);

        var list = new StackPanel { Margin = new Thickness(4) };
        list.Children.Add(new TextBlock { Text = "Назначенные поездки", FontSize = 17, Margin = new Thickness(0, 0, 0, 6) });
        bookingGrid.AutoGenerateColumns = false; bookingGrid.IsReadOnly = true; bookingGrid.CanUserAddRows = false;
        bookingGrid.Columns.Add(new DataGridTextColumn { Header = "Житель", Binding = new Binding(nameof(BookingRow.Resident)), Width = 170 });
        bookingGrid.Columns.Add(new DataGridTextColumn { Header = "Пункт выхода", Binding = new Binding(nameof(BookingRow.Destination)), Width = 180 });
        bookingGrid.Columns.Add(new DataGridTextColumn { Header = "Время", Binding = new Binding(nameof(BookingRow.At)), Width = 115 });
        bookingGrid.Columns.Add(new DataGridTextColumn { Header = "Статус", Binding = new Binding(nameof(BookingRow.State)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        bookingGrid.ItemsSource = bookings; list.Children.Add(bookingGrid); root.Children.Add(list);
        return root;
    }

    private static void AddField(Panel row, string label, Control control, double width)
    {
        control.Width = width; control.Margin = new Thickness(3);
        var box = new StackPanel { Margin = new Thickness(1) };
        box.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Brushes.LightGray }); box.Children.Add(control); row.Children.Add(box);
    }
    private void RefreshDestinations()
    {
        if (linePicker.SelectedValue is not Guid lineId) { destinationPicker.ItemsSource = null; return; }
        var priorDestination = (destinationPicker.SelectedItem as StopOption)?.Id;
        var line = world.City.BusLines.FirstOrDefault(l => l.Id == lineId);
        destinationPicker.ItemsSource = line?.StopBuildingIds.Where(id => id != stopId).Select(id => world.City.Buildings.FirstOrDefault(b => b.Id == id))
            .Where(b => b != null).Select(b => new StopOption(b!.Id, b.Name)).ToArray();
        destinationPicker.SelectedItem = destinationPicker.Items.Cast<StopOption>().FirstOrDefault(s => s.Id == priorDestination) ?? destinationPicker.Items.Cast<StopOption>().FirstOrDefault();
    }
    private void Schedule()
    {
        if (residentPicker.SelectedValue is not Guid residentId || linePicker.SelectedValue is not Guid lineId ||
            destinationPicker.SelectedValue is not Guid destinationId || boardDate.SelectedDate is not DateTime day ||
            !DateTime.TryParseExact(boardTime.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        { main.Notifications.Warning("Поездка не назначена", "Выберите жителя, маршрут, пункт выхода, день и время в формате чч:мм."); return; }
        var at = day.Date.Add(time.TimeOfDay);
        main.RunModuleAction(world, "Назначение поездки на автобусе", () => TransitService.SchedulePassenger(world, lineId, residentId, stopId, destinationId, at), true);
        RefreshFromCity();
    }
    private static string StatusTitle(BusBookingStatus status) => status switch
    { BusBookingStatus.Scheduled => "Запланирована", BusBookingStatus.WalkingToStop => "Идёт к остановке", BusBookingStatus.WaitingAtStop => "Ждёт автобус", BusBookingStatus.Onboard => "В автобусе", _ => status.ToString() };
    private sealed record ResidentOption(Guid Id, string Name);
    private sealed record LineOption(Guid Id, string Name);
    private sealed record StopOption(Guid Id, string Name);
    private sealed record ArrivalRow(string Line, string At, string Load, string State);
    private sealed record BookingRow(string Resident, string Destination, string At, string State);
}
