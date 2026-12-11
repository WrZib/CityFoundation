using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Transport;

/// <summary>Moves legacy demonstration buses and scheduled public transport lines.</summary>
public sealed class TransitSystem : ISimulationSystem
{
    private readonly JourneyService journeys = new();

    public static BusLine? FindLine(World world, Guid? from, Guid to) =>
        world.Clock.Now.Hour is >= 6 and < 22 && from != null ? world.City.BusLines.FirstOrDefault(line =>
            line.StopBuildingIds.Contains(from.Value) && line.StopBuildingIds.Contains(to) && line.StopBuildingIds.Count >= 2 &&
            world.City.Vehicles.Any(v => v.Id == line.VehicleId)) : null;

    // Kept for the demonstration district and older saves. New player-created lines use TransitService.
    public static BusLine CreateLine(World world, IEnumerable<Guid> stopIds)
    {
        var stops = stopIds.Distinct().ToList();
        if (stops.Count < 2 || stops.Any(id => CityBuildingService.Find(world, id) is null))
            throw new InvalidOperationException("Для автобуса нужны как минимум два существующих здания с остановками.");
        var planner = new RoutePlanner();
        for (int i = 0; i < stops.Count; i++)
            if (planner.Find(world, CityBuildingService.Find(world, stops[i])!.Entrance,
                CityBuildingService.Find(world, stops[(i + 1) % stops.Count])!.Entrance, TravelMode.Bus, 50).Cells.Count == 0)
                throw new InvalidOperationException($"Нет автомобильного пути от «{CityBuildingService.Find(world, stops[i])!.Name}» до «{CityBuildingService.Find(world, stops[(i + 1) % stops.Count])!.Name}». Соедините дороги и проверьте одностороннее движение.");
        var line = new BusLine { Id = world.City.NewId(), Name = $"Маршрут {world.City.BusLines.Count + 1}", StopBuildingIds = stops, NextStopIndex = 1 };
        var first = CityBuildingService.Find(world, stops[0])!;
        var bus = new Vehicle { Id = world.City.NewId(), Kind = VehicleKind.Bus, TransitLineId = line.Id,
            CurrentBuildingId = first.Id, Position = MapPosition.Center(first.Entrance), MaximumSpeedKmH = 50, Capacity = TransitService.BusCapacity };
        line.VehicleId = bus.Id; world.City.BusLines.Add(line); world.City.Vehicles.Add(bus); world.City.Revision++;
        world.City.Log(world.Clock.Now, $"Запущен автобус: {line.Name}, остановок {stops.Count}.");
        return line;
    }

    public void Update(World world, TimeSpan gameTimeStep)
    {
        UpdateBookings(world, gameTimeStep);
        foreach (var line in world.City.BusLines.ToArray())
        {
            if (line.UsesDailySchedule) UpdateScheduledLine(world, line, gameTimeStep);
            else UpdateLegacyLine(world, line, gameTimeStep);
        }
    }

    private void UpdateBookings(World world, TimeSpan gameTimeStep)
    {
        foreach (var booking in world.City.BusBookings.Where(b => b.Status is BusBookingStatus.Scheduled or BusBookingStatus.WalkingToStop).ToArray())
        {
            var resident = world.City.Residents.FirstOrDefault(p => p.Id == booking.ResidentId && p.IsAlive);
            var stop = CityBuildingService.Find(world, booking.BoardingStopId);
            var line = world.City.BusLines.FirstOrDefault(l => l.Id == booking.LineId && l.UsesDailySchedule);
            if (resident is null || stop?.Kind != BuildingKind.BusStop || line is null ||
                !line.StopBuildingIds.Contains(booking.DestinationStopId))
            { CancelBooking(world, booking, resident, "остановка или маршрут недоступны"); continue; }
            if (booking.Status == BusBookingStatus.Scheduled && world.Clock.Now >= booking.WalkStartsAt)
            {
                Guid? originId = resident.CurrentBuildingId;
                if (resident.CurrentVehicleId is { } vehicleId && world.City.Vehicles.FirstOrDefault(v => v.Id == vehicleId) is { } currentVehicle)
                {
                    originId = null; // Start the pedestrian route at the resident's actual road position.
                    currentVehicle.PassengerIds.Remove(resident.Id);
                    if (currentVehicle.OwnerResidentId == resident.Id)
                    {
                        currentVehicle.Journey = null;
                        currentVehicle.CurrentBuildingId = null;
                        foreach (var passengerId in currentVehicle.PassengerIds.ToArray())
                            if (world.City.Residents.FirstOrDefault(p => p.Id == passengerId) is { } passenger)
                            { passenger.CurrentVehicleId = null; passenger.CurrentBuildingId = null; }
                        currentVehicle.PassengerIds.Clear();
                    }
                }
                resident.CurrentBusBookingId = booking.Id;
                resident.CurrentVehicleId = null;
                resident.Journey = journeys.Create(world, originId, booking.BoardingStopId,
                    resident.Position, TravelMode.Pedestrian, 60);
                if (resident.Journey.Status == JourneyStatus.Blocked)
                { CancelBooking(world, booking, resident, "до остановки нет пешеходного маршрута"); continue; }
                booking.Status = resident.CurrentBuildingId == booking.BoardingStopId
                    ? BusBookingStatus.WaitingAtStop : BusBookingStatus.WalkingToStop;
                if (booking.Status == BusBookingStatus.WaitingAtStop) resident.Journey = null;
            }
            if (booking.Status != BusBookingStatus.WalkingToStop || resident.Journey is not { } walking) continue;
            resident.Position = journeys.Advance(world, walking, resident.Position, gameTimeStep, 60);
            resident.Activity = walking.Status == JourneyStatus.Blocked ? ResidentActivity.Blocked : ResidentActivity.Walking;
            resident.Problem = walking.Problem;
            if (walking.IsFinished)
            {
                resident.CurrentBuildingId = stop.Id; resident.Journey = null;
                resident.Position = MapPosition.Center(stop.Entrance); resident.Activity = ResidentActivity.WaitingForBus;
                resident.Problem = "Ждёт назначенный автобус."; booking.Status = BusBookingStatus.WaitingAtStop;
            }
        }
    }

    private void UpdateScheduledLine(World world, BusLine line, TimeSpan gameTimeStep)
    {
        var bus = world.City.Vehicles.FirstOrDefault(v => v.Id == line.VehicleId);
        if (bus is null) { line.Problem = "Автобус отсутствует."; return; }
        if (world.City.Incidents.IsBroken(bus.Id)) { line.Problem = "Автобус сломан. Ожидание ремонта."; return; }
        for (int i = line.StopBuildingIds.Count - 1; i >= 0; i--)
            if (CityBuildingService.Find(world, line.StopBuildingIds[i])?.Kind != BuildingKind.BusStop)
            {
                var removed = line.StopBuildingIds[i]; line.StopBuildingIds.RemoveAt(i);
                if (i < line.StopDwellMinutes.Count) line.StopDwellMinutes.RemoveAt(i);
                foreach (var booking in world.City.BusBookings.Where(b => b.LineId == line.Id &&
                    (b.BoardingStopId == removed || b.DestinationStopId == removed) && b.Status is not (BusBookingStatus.Arrived or BusBookingStatus.Cancelled)).ToArray())
                    CancelBooking(world, booking, world.City.Residents.FirstOrDefault(p => p.Id == booking.ResidentId), "остановка удалена");
            }
        if (line.StopBuildingIds.Count < 2) { line.Problem = "Для работы маршрута нужны две остановки."; return; }
        line.Direction = line.Direction < 0 ? -1 : 1;
        line.CurrentStopIndex = Math.Clamp(line.CurrentStopIndex, 0, line.StopBuildingIds.Count - 1);

        if (bus.Journey is { IsFinished: false } retarget && !line.StopBuildingIds.Contains(retarget.DestinationBuildingId))
        {
            int replacementIndex = line.CurrentStopIndex + line.Direction;
            if (replacementIndex < 0 || replacementIndex >= line.StopBuildingIds.Count)
            { line.Direction = -line.Direction; replacementIndex = line.CurrentStopIndex + line.Direction; }
            if (replacementIndex >= 0 && replacementIndex < line.StopBuildingIds.Count)
                JourneyService.Retarget(retarget, line.StopBuildingIds[replacementIndex]);
        }

        if (bus.Journey is { IsFinished: false } moving)
        { line.Problem = moving.Problem; SyncPassengers(world, line, bus); return; }
        if (bus.Journey is { IsFinished: true } arrived)
        {
            bus.CurrentBuildingId = arrived.DestinationBuildingId;
            bus.Journey = null;
            line.CurrentStopIndex = line.StopBuildingIds.IndexOf(arrived.DestinationBuildingId);
            line.DwellSecondsRemaining = DwellAt(line, line.CurrentStopIndex) * 60;
            if (line.CurrentStopIndex == 0 || line.CurrentStopIndex == line.StopBuildingIds.Count - 1)
            {
                line.Direction = -line.Direction;
                line.NextDepartureAt = world.Clock.Now.Date.AddDays(1).Add(line.StartTime);
            }
        }

        if (bus.CurrentBuildingId is not { } stopId || !line.StopBuildingIds.Contains(stopId))
        { line.Problem = "Автобус ожидает у остановки маршрута."; return; }
        int stopIndex = line.StopBuildingIds.IndexOf(stopId);
        foreach (var passengerId in bus.PassengerIds.ToArray())
        {
            var booking = world.City.BusBookings.FirstOrDefault(b => b.ResidentId == passengerId && b.LineId == line.Id && b.Status == BusBookingStatus.Onboard);
            if (booking?.DestinationStopId != stopId) continue;
            bus.PassengerIds.Remove(passengerId);
            var person = world.City.Residents.FirstOrDefault(p => p.Id == passengerId);
            if (person is null) continue;
            person.CurrentVehicleId = null; person.CurrentBuildingId = stopId; person.Position = bus.Position;
            person.CurrentBusBookingId = null; person.Journey = null; person.Activity = ResidentActivity.AtHome; person.Problem = "";
            booking.Status = BusBookingStatus.Arrived;
        }
        foreach (var booking in world.City.BusBookings.Where(b => b.LineId == line.Id && b.BoardingStopId == stopId &&
            b.BoardAt <= world.Clock.Now && b.Status == BusBookingStatus.WaitingAtStop).ToArray())
        {
            int destinationIndex = line.StopBuildingIds.IndexOf(booking.DestinationStopId);
            bool ahead = line.Direction > 0 ? destinationIndex > stopIndex : destinationIndex < stopIndex;
            if (!ahead || bus.PassengerIds.Count >= bus.Capacity) continue;
            var person = world.City.Residents.FirstOrDefault(p => p.Id == booking.ResidentId && p.IsAlive);
            if (person is null) { booking.Status = BusBookingStatus.Cancelled; continue; }
            bus.PassengerIds.Add(person.Id); person.CurrentVehicleId = bus.Id; person.CurrentBuildingId = null;
            person.Position = bus.Position; person.Activity = ResidentActivity.RidingBus; person.Problem = "";
            booking.Status = BusBookingStatus.Onboard;
        }
        SyncPassengers(world, line, bus);

        bool endpoint = stopIndex == 0 || stopIndex == line.StopBuildingIds.Count - 1;
        if (endpoint)
        {
            if (line.NextDepartureAt is null)
                line.NextDepartureAt = TransitService.NextStart(world.Clock.Now, line.StartTime);
            if (line.NextDepartureAt is { } terminalDeparture && world.Clock.Now < terminalDeparture) return;
        }
        else
        {
            line.DwellSecondsRemaining -= gameTimeStep.TotalSeconds;
            if (line.DwellSecondsRemaining > 0) return;
        }

        int nextIndex = stopIndex + line.Direction;
        if (nextIndex < 0 || nextIndex >= line.StopBuildingIds.Count) return;
        line.NextDepartureAt = null;
        bus.Journey = journeys.Create(world, stopId, line.StopBuildingIds[nextIndex], bus.Position, TravelMode.Bus, bus.MaximumSpeedKmH);
        line.Problem = bus.Journey.Problem;
    }

    private static int DwellAt(BusLine line, int index) => line.StopDwellMinutes.Count > index ? Math.Clamp(line.StopDwellMinutes[index], 0, 240) : 2;

    private static void SyncPassengers(World world, BusLine line, Vehicle bus)
    {
        foreach (var passengerId in bus.PassengerIds)
            if (world.City.Residents.FirstOrDefault(p => p.Id == passengerId && p.IsAlive) is { } person)
            { person.Position = bus.Position; person.Activity = ResidentActivity.RidingBus; }
    }

    private static void CancelBooking(World world, BusPassengerBooking booking, Resident? resident, string reason)
    {
        booking.Status = BusBookingStatus.Cancelled;
        if (resident != null)
        {
            var bus = world.City.Vehicles.FirstOrDefault(v => v.PassengerIds.Contains(resident.Id));
            bus?.PassengerIds.Remove(resident.Id);
            resident.CurrentVehicleId = null; resident.CurrentBusBookingId = null; resident.Journey = null;
            if (resident.IsAlive) { resident.CurrentBuildingId = null; resident.Activity = ResidentActivity.AtHome; resident.Problem = "Поездка отменена: " + reason + "."; }
        }
    }

    private void UpdateLegacyLine(World world, BusLine line, TimeSpan gameTimeStep)
    {
        var bus = world.City.Vehicles.FirstOrDefault(v => v.Id == line.VehicleId);
        if (bus is null) { line.Problem = "Автобус отсутствует."; return; }
        if (world.City.Incidents.IsBroken(bus.Id)) { line.Problem = "Автобус сломан. Ожидание ремонта."; return; }
        line.StopBuildingIds.RemoveAll(id => CityBuildingService.Find(world, id) is null);
        if (bus.Journey is { IsFinished: false } moving)
        { if (CityBuildingService.Find(world, moving.DestinationBuildingId) is null && line.StopBuildingIds.Count > 0) JourneyService.Retarget(moving, line.StopBuildingIds[0]); line.Problem = moving.Problem; return; }
        if (bus.Journey is { IsFinished: true } arrived)
        {
            bus.CurrentBuildingId = arrived.DestinationBuildingId; bus.Journey = null; line.DwellSecondsRemaining = 30;
            int index = line.StopBuildingIds.IndexOf(arrived.DestinationBuildingId);
            line.NextStopIndex = line.StopBuildingIds.Count == 0 ? 0 : (index + 1) % line.StopBuildingIds.Count;
        }
        if (bus.CurrentBuildingId is not { } stop) return;
        foreach (var passengerId in bus.PassengerIds.ToArray())
        {
            var person = world.City.Residents.FirstOrDefault(p => p.Id == passengerId);
            if (person is null || !person.IsAlive) { bus.PassengerIds.Remove(passengerId); continue; }
            if (person.Journey?.DestinationBuildingId != stop && line.StopBuildingIds.Contains(person.Journey?.DestinationBuildingId ?? Guid.Empty)) continue;
            bus.PassengerIds.Remove(passengerId); person.CurrentVehicleId = null; person.CurrentBuildingId = stop; person.Position = bus.Position;
            if (person.Journey != null) person.Journey.Status = JourneyStatus.Arrived;
            person.Problem = ""; person.Activity = ResidentActivity.AtHome;
        }
        bool serviceHours = world.Clock.Now.Hour is >= 6 and < 22;
        if (serviceHours)
            foreach (var person in world.City.Residents.Where(p => p.IsAlive && p.CurrentVehicleId is null &&
                p.Journey is { Status: JourneyStatus.WaitingForBus } trip && trip.OriginBuildingId == stop && line.StopBuildingIds.Contains(trip.DestinationBuildingId)))
            {
                if (bus.PassengerIds.Count >= bus.Capacity) break;
                bus.PassengerIds.Add(person.Id); person.CurrentVehicleId = bus.Id; person.CurrentBuildingId = null;
                person.Position = bus.Position; person.Activity = ResidentActivity.RidingBus; person.Problem = "";
            }
        if (line.StopBuildingIds.Count < 2 || !serviceHours && bus.PassengerIds.Count == 0) return;
        line.DwellSecondsRemaining -= gameTimeStep.TotalSeconds;
        if (line.DwellSecondsRemaining > 0) return;
        line.NextStopIndex %= line.StopBuildingIds.Count;
        bus.Journey = journeys.Create(world, stop, line.StopBuildingIds[line.NextStopIndex], bus.Position, TravelMode.Bus, bus.MaximumSpeedKmH);
        line.Problem = bus.Journey.Problem;
    }
}
