using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using Library.Models;
using Library.Population;
using Library.Transport;
using CityFoundation.ViewModels;

namespace CityFoundation;

public partial class TerminalWindow : Window
{
    private readonly MainViewModel main;
    private readonly World world;
    private readonly Guid terminalId;
    private readonly ScheduledTransportMode mode;
    private long cityRevision = -1, transportRevision = -1, roadRevision = -1;

    public TerminalWindow(Window owner, MainViewModel main, Guid terminalId)
    {
        InitializeComponent();
        Owner = owner;
        this.main = main;
        world = main.World ?? throw new InvalidOperationException("Мир ещё не загружен.");
        this.terminalId = terminalId;
        var terminal = world.City.Buildings.FirstOrDefault(b => b.Id == terminalId)
            ?? throw new InvalidOperationException("Терминал уже снесён.");
        mode = ScheduledTransportService.ModeFor(terminal.Kind);
        Title = CityBuildingService.Title(terminal.Kind);
        TerminalTitle.Text = $"{Title}: {terminal.Name}";
        DepartureDate.SelectedDate = world.Clock.Now.Date;
        DepartureDate.DisplayDateStart = world.Clock.Now.Date;
        ScheduleGrid.ItemsSource = rows;
        main.CityChanged += RefreshFromCity;
        Closed += (_, _) => main.CityChanged -= RefreshFromCity;
        RefreshFromCity(true);
    }

    private readonly ObservableCollection<TripRow> rows = new();

    public void RefreshFromCity() => RefreshFromCity(false);

    private void RefreshFromCity(bool force)
    {
        if (!ReferenceEquals(main.World, world)) { Close(); return; }
        if (!force && cityRevision == world.City.Revision && transportRevision == world.City.ScheduledTransport.Revision &&
            roadRevision == world.RoadNetwork.Revision) return;
        cityRevision = world.City.Revision;
        transportRevision = world.City.ScheduledTransport.Revision;
        roadRevision = world.RoadNetwork.Revision;
        var terminal = world.City.Buildings.FirstOrDefault(b => b.Id == terminalId);
        if (terminal is null) { Close(); return; }

        var terminals = world.City.Buildings.Where(b => b.Kind == terminal.Kind).ToArray();
        DestinationSelector.ItemsSource = terminals.Where(b => b.Id != terminalId)
            .Select(b => new TerminalOption(b.Id, b.Name)).ToArray();
        if (DestinationSelector.SelectedIndex < 0 && DestinationSelector.Items.Count > 0) DestinationSelector.SelectedIndex = 0;
        var reserved = world.City.ScheduledTransport.Trips.Where(t => t.Status == ScheduledTransportStatus.Scheduled)
            .SelectMany(t => t.PassengerIds).ToHashSet();
        var connectedHomes = world.City.Buildings.Where(b => b.Kind == BuildingKind.Home &&
                world.RoadNetwork.FindShortestRoute(b.Entrance, terminal.Entrance, TravelMode.Pedestrian).Count > 0)
            .Select(b => b.Id).ToHashSet();
        var homeByHousehold = world.City.Households.ToDictionary(h => h.Id, h => h.HomeId);
        var reservedBus = world.City.BusBookings.Where(b => b.Status is BusBookingStatus.Scheduled or BusBookingStatus.WalkingToStop or BusBookingStatus.WaitingAtStop or BusBookingStatus.Onboard)
            .Select(b => b.ResidentId).ToHashSet();
        var residents = world.City.Residents.Where(r => r.IsAlive && r.CurrentScheduledTripId == null && r.CurrentBusBookingId == null && !reserved.Contains(r.Id) && !reservedBus.Contains(r.Id) &&
                homeByHousehold.TryGetValue(r.HouseholdId, out var homeId) && homeId is Guid home && connectedHomes.Contains(home))
            .OrderBy(r => r.Name).Select(r => new ResidentOption(r.Id, $"{r.Name}, {r.AgeAt(world.Clock.Now)} лет")).ToArray();
        Guid? prior = (ResidentSelector.SelectedItem as ResidentOption)?.Id;
        ResidentSelector.ItemsSource = residents;
        ResidentSelector.SelectedItem = residents.FirstOrDefault(r => r.Id == prior) ?? residents.FirstOrDefault();

        var trips = ScheduledTransportService.ForTerminal(world, terminalId);
        rows.Clear();
        foreach (var trip in trips.OrderBy(t => t.Status == ScheduledTransportStatus.Arrived ? 1 : 0)
                     .ThenBy(t => t.DepartureAt))
        {
            var origin = world.City.Buildings.FirstOrDefault(b => b.Id == trip.OriginTerminalId);
            var destination = world.City.Buildings.FirstOrDefault(b => b.Id == trip.DestinationTerminalId);
            string passengers = string.Join(", ", trip.PassengerIds.Select(id => world.City.Residents.FirstOrDefault(p => p.Id == id)?.Name).Where(n => n != null));
            rows.Add(new TripRow(
                trip.OriginTerminalId == terminalId ? "Отправление" : "Прибытие",
                trip.OriginTerminalId == terminalId ? $"{terminal.Name} → {destination?.Name ?? "снесён"}" : $"{origin?.Name ?? "снесён"} → {terminal.Name}",
                trip.DepartureAt.ToString("dd.MM.yyyy HH:mm"), trip.ArrivalAt.ToString("dd.MM.yyyy HH:mm"),
                string.IsNullOrEmpty(passengers) ? "—" : passengers, StatusTitle(trip.Status, mode)));
        }

        var active = trips.Where(t => t.Status is ScheduledTransportStatus.Scheduled or ScheduledTransportStatus.InTransit).ToArray();
        var nextDeparture = active.Where(t => t.OriginTerminalId == terminalId && t.Status == ScheduledTransportStatus.Scheduled)
            .OrderBy(t => t.DepartureAt).FirstOrDefault();
        var nextArrival = active.Where(t => t.DestinationTerminalId == terminalId)
            .OrderBy(t => t.ArrivalAt).FirstOrDefault();
        NextDeparture.Text = nextDeparture is null ? "Следующее отправление: нет запланированных рейсов" :
            $"Следующее отправление: {nextDeparture.DepartureAt:dd.MM.yyyy HH:mm} · {world.City.Residents.FirstOrDefault(p => p.Id == nextDeparture.PassengerIds.FirstOrDefault())?.Name ?? "пассажиры"}";
        NextArrival.Text = nextArrival is null ? "Следующее прибытие: нет запланированных рейсов" :
            $"Следующее прибытие: {nextArrival.ArrivalAt:dd.MM.yyyy HH:mm} · {world.City.Residents.FirstOrDefault(p => p.Id == nextArrival.PassengerIds.FirstOrDefault())?.Name ?? "пассажиры"}";

        string seaHint = mode == ScheduledTransportMode.Sea ? " Порты должны выходить к воде, между ними нужен непрерывный водный путь." : "";
        TerminalStatus.Text = terminals.Length < 2
            ? $"Для рейса нужно не менее двух {(mode == ScheduledTransportMode.Air ? "аэропортов" : "морских портов")}. Постройте ещё один терминал.{seaHint}"
            : $"Игровое время: {world.Clock.Now:dd.MM.yyyy HH:mm}. Вместимость: {(mode == ScheduledTransportMode.Air ? ScheduledTransportService.PlaneCapacity : ScheduledTransportService.ShipCapacity)} пассажиров на рейс.{seaHint}";
        ScheduleButton.IsEnabled = terminals.Length >= 2 && residents.Length > 0;
    }

    private void ScheduleClick(object sender, RoutedEventArgs e)
    {
        if (ResidentSelector.SelectedValue is not Guid residentId || DestinationSelector.SelectedValue is not Guid destinationId ||
            DepartureDate.SelectedDate is not DateTime day ||
            !DateTime.TryParseExact(DepartureTime.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTime))
        {
            main.Notifications.Warning("Не удалось назначить рейс", "Выберите жителя, терминал, день и время в формате чч:мм.");
            return;
        }
        var departureAt = day.Date.Add(parsedTime.TimeOfDay);
        main.RunModuleAction(world, mode == ScheduledTransportMode.Air ? "Назначение авиарейса" : "Назначение морского рейса",
            () => ScheduledTransportService.SchedulePassenger(world, residentId, terminalId, destinationId, departureAt), true);
        RefreshFromCity(true);
    }

    private static string StatusTitle(ScheduledTransportStatus status, ScheduledTransportMode mode) => status switch
    {
        ScheduledTransportStatus.Scheduled => "Запланирован",
        ScheduledTransportStatus.InTransit => mode == ScheduledTransportMode.Air ? "В полёте" : "В пути",
        ScheduledTransportStatus.Arrived => "Прибыл",
        _ => "Отменён"
    };

    private sealed record TerminalOption(Guid Id, string Label);
    private sealed record ResidentOption(Guid Id, string Label);
    private sealed record TripRow(string Direction, string Route, string Departure, string Arrival, string Passengers, string Status);
}
