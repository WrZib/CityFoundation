using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Transport;

public static class TransitService
{
    public const int BusCapacity = 16;

    public static BusLine CreateScheduledLine(World world, string name, IReadOnlyList<(Guid StopId, int DwellMinutes)> stops, TimeSpan startTime)
    {
        if (stops.Count < 2) throw new InvalidOperationException("Добавьте в маршрут как минимум две автобусные остановки.");
        if (stops.Select(s => s.StopId).Distinct().Count() != stops.Count)
            throw new InvalidOperationException("Одна остановка не может повторяться в одном маршруте.");
        if (startTime < TimeSpan.Zero || startTime >= TimeSpan.FromDays(1))
            throw new InvalidOperationException("Укажите время начала рейса в пределах суток.");
        var buildings = stops.Select(s => world.City.Buildings.FirstOrDefault(b => b.Id == s.StopId && b.Kind == BuildingKind.BusStop)
            ?? throw new InvalidOperationException("Маршрут может включать только построенные автобусные остановки.")).ToArray();
        if (stops.Any(s => s.DwellMinutes is < 0 or > 240))
            throw new InvalidOperationException("Время стоянки должно быть от 0 до 240 минут.");
        var planner = new RoutePlanner();
        for (int i = 0; i + 1 < buildings.Length; i++)
        {
            if (planner.Find(world, buildings[i].Entrance, buildings[i + 1].Entrance, TravelMode.Bus, 50).Cells.Count == 0 ||
                planner.Find(world, buildings[i + 1].Entrance, buildings[i].Entrance, TravelMode.Bus, 50).Cells.Count == 0)
                throw new InvalidOperationException($"Остановки «{buildings[i].Name}» и «{buildings[i + 1].Name}» не соединены дорогой в обоих направлениях.");
        }
        name = string.IsNullOrWhiteSpace(name) ? $"Маршрут {world.City.BusLines.Count + 1}" : name.Trim();
        if (name.Length > 80) throw new InvalidOperationException("Название маршрута не должно превышать 80 символов.");
        var line = new BusLine
        {
            Id = world.City.NewId(), Name = name, StopBuildingIds = stops.Select(s => s.StopId).ToList(),
            StopDwellMinutes = stops.Select(s => s.DwellMinutes).ToList(), UsesDailySchedule = true,
            StartTime = startTime, Direction = 1, CurrentStopIndex = 0
        };
        var first = buildings[0];
        var bus = new Vehicle { Id = world.City.NewId(), Kind = VehicleKind.Bus, TransitLineId = line.Id,
            CurrentBuildingId = first.Id, Position = MapPosition.Center(first.Entrance), MaximumSpeedKmH = 50, Capacity = BusCapacity };
        line.VehicleId = bus.Id;
        line.NextDepartureAt = NextStart(world.Clock.Now, startTime);
        world.City.BusLines.Add(line); world.City.Vehicles.Add(bus);
        world.City.Revision++;
        world.City.Log(world.Clock.Now, $"Создан автобусный маршрут «{line.Name}», остановок: {stops.Count}.");
        return line;
    }

    public static void RemoveStop(World world, Guid stopId)
    {
        foreach (var booking in world.City.BusBookings.Where(b => (b.BoardingStopId == stopId || b.DestinationStopId == stopId) &&
            b.Status is BusBookingStatus.Scheduled or BusBookingStatus.WalkingToStop or BusBookingStatus.WaitingAtStop or BusBookingStatus.Onboard))
        {
            booking.Status = BusBookingStatus.Cancelled;
            var resident = world.City.Residents.FirstOrDefault(p => p.Id == booking.ResidentId);
            if (resident != null)
            {
                foreach (var bus in world.City.Vehicles) bus.PassengerIds.Remove(resident.Id);
                resident.CurrentVehicleId = null; resident.CurrentBusBookingId = null; resident.Journey = null;
                if (resident.IsAlive) { resident.CurrentBuildingId = null; resident.Activity = ResidentActivity.AtHome; resident.Problem = "Поездка отменена: автобусная остановка снесена."; }
            }
        }
        foreach (var line in world.City.BusLines.Where(l => l.UsesDailySchedule && l.StopBuildingIds.Contains(stopId)).ToArray())
        {
            var bus = world.City.Vehicles.FirstOrDefault(v => v.Id == line.VehicleId);
            int oldIndex = line.StopBuildingIds.IndexOf(stopId);
            line.StopBuildingIds.RemoveAt(oldIndex);
            if (oldIndex < line.StopDwellMinutes.Count) line.StopDwellMinutes.RemoveAt(oldIndex);
            if (oldIndex < line.CurrentStopIndex) line.CurrentStopIndex--;
            if (line.StopBuildingIds.Count < 2)
            {
                world.City.BusLines.Remove(line);
                if (bus != null)
                {
                    world.City.Incidents.Breakdowns.RemoveAll(item => item.VehicleId == bus.Id);
                    world.City.Vehicles.Remove(bus);
                }
                continue;
            }
            line.CurrentStopIndex = Math.Clamp(line.CurrentStopIndex, 0, line.StopBuildingIds.Count - 1);
            line.NextStopIndex = Math.Clamp(line.NextStopIndex, 0, line.StopBuildingIds.Count - 1);
            if (bus?.Journey is null && bus?.CurrentBuildingId == stopId)
            {
                bus.CurrentBuildingId = line.StopBuildingIds[line.CurrentStopIndex];
                if (CityBuildingService.Find(world, bus.CurrentBuildingId) is { } replacement) bus.Position = MapPosition.Center(replacement.Entrance);
            }
        }
    }


    public static BusPassengerBooking SchedulePassenger(World world, Guid lineId, Guid residentId, Guid boardingStopId,
        Guid destinationStopId, DateTime boardAt)
    {
        var line = world.City.BusLines.FirstOrDefault(l => l.Id == lineId && l.UsesDailySchedule)
            ?? throw new InvalidOperationException("Выберите действующий маршрут.");
        var resident = world.City.Residents.FirstOrDefault(r => r.Id == residentId && r.IsAlive)
            ?? throw new InvalidOperationException("Выберите живого жителя.");
        if (!line.StopBuildingIds.Contains(boardingStopId) || !line.StopBuildingIds.Contains(destinationStopId) || boardingStopId == destinationStopId)
            throw new InvalidOperationException("Выберите две разные остановки этого маршрута.");
        if (boardAt <= world.Clock.Now || boardAt < GameClock.Epoch)
            throw new InvalidOperationException("Выберите день и время позже текущего игрового времени.");
        if (resident.CurrentScheduledTripId != null || resident.CurrentBusBookingId != null ||
            world.City.ScheduledTransport.Trips.Any(t => t.PassengerIds.Contains(residentId) && t.Status == ScheduledTransportStatus.Scheduled) ||
            world.City.BusBookings.Any(b => b.ResidentId == residentId && b.Status is BusBookingStatus.Scheduled or BusBookingStatus.WalkingToStop or BusBookingStatus.WaitingAtStop or BusBookingStatus.Onboard))
            throw new InvalidOperationException("У жителя уже назначена поездка.");
        var homeId = world.City.Households.FirstOrDefault(h => h.Id == resident.HouseholdId)?.HomeId;
        var home = CityBuildingService.Find(world, homeId);
        var stop = CityBuildingService.Find(world, boardingStopId)!;
        var walk = home?.Kind == BuildingKind.Home
            ? new RoutePlanner().Find(world, home.Entrance, stop.Entrance, TravelMode.Pedestrian)
            : new RouteResult([], 0, 0);
        if (walk.Cells.Count == 0)
            throw new InvalidOperationException("Житель не может дойти от дома до этой остановки: соедините их пешеходной дорогой.");
        var walkStartsAt = boardAt.AddSeconds(-walk.EstimatedSeconds);
        if (walkStartsAt <= world.Clock.Now)
            throw new InvalidOperationException("До посадки нужно оставить время, чтобы житель успел дойти от дома до остановки.");
        var booking = new BusPassengerBooking
        {
            Id = world.City.NewId(), LineId = lineId, ResidentId = residentId,
            BoardingStopId = boardingStopId, DestinationStopId = destinationStopId,
            BoardAt = boardAt, WalkStartsAt = walkStartsAt, Status = BusBookingStatus.Scheduled
        };
        world.City.BusBookings.Add(booking);
        world.City.Revision++;
        world.City.Log(world.Clock.Now, $"{resident.Name}: поездка по маршруту «{line.Name}» назначена на {boardAt:dd.MM.yyyy HH:mm}.");
        return booking;
    }

    public static IReadOnlyList<BusArrival> UpcomingAtStop(World world, Guid stopId)
    {
        var result = new List<BusArrival>();
        foreach (var line in world.City.BusLines.Where(l => l.UsesDailySchedule && l.StopBuildingIds.Contains(stopId)))
        {
            var bus = world.City.Vehicles.FirstOrDefault(v => v.Id == line.VehicleId);
            if (bus is null) continue;
            int index = Math.Clamp(line.CurrentStopIndex, 0, line.StopBuildingIds.Count - 1);
            int direction = line.Direction < 0 ? -1 : 1;
            var at = world.Clock.Now;
            string state = "Подходит";
            if (bus.Journey is { IsFinished: false } moving)
            {
                index = line.StopBuildingIds.IndexOf(moving.DestinationBuildingId);
                if (index < 0) continue;
                at = at.AddSeconds(Math.Max(0, EstimateRemaining(world, moving, bus.MaximumSpeedKmH)));
                if (line.StopBuildingIds[index] == stopId)
                { result.Add(new(line.Id, line.Name, at, bus.PassengerIds.Count, "Следующая остановка")); continue; }
            }
            else if (bus.CurrentBuildingId is { } currentId)
            {
                index = line.StopBuildingIds.IndexOf(currentId);
                if (index < 0) index = Math.Clamp(line.CurrentStopIndex, 0, line.StopBuildingIds.Count - 1);
                if (line.StopBuildingIds[index] == stopId)
                { result.Add(new(line.Id, line.Name, at, bus.PassengerIds.Count, line.NextDepartureAt is null ? "На остановке" : $"Отправление {line.NextDepartureAt:HH:mm}")); continue; }
                if (IsEndpoint(line, index) && line.NextDepartureAt is { } departure) at = departure;
                else at = at.AddSeconds(Math.Max(0, line.DwellSecondsRemaining));
            }
            else continue;

            int stepDirection = direction;
            for (int step = 0; step < line.StopBuildingIds.Count * 2 + 2; step++)
            {
                int next = index + stepDirection;
                if (next < 0 || next >= line.StopBuildingIds.Count)
                {
                    stepDirection = -stepDirection;
                    at = at.Date.AddDays(1).Add(line.StartTime);
                    next = index + stepDirection;
                    if (next < 0 || next >= line.StopBuildingIds.Count) break;
                }
                var from = CityBuildingService.Find(world, line.StopBuildingIds[index]);
                var to = CityBuildingService.Find(world, line.StopBuildingIds[next]);
                if (from is null || to is null) break;
                double legSeconds = new RoutePlanner().Find(world, from.Entrance, to.Entrance, TravelMode.Bus, bus.MaximumSpeedKmH).EstimatedSeconds;
                at = at.AddSeconds(legSeconds);
                index = next;
                if (line.StopBuildingIds[index] == stopId)
                { result.Add(new(line.Id, line.Name, at, bus.PassengerIds.Count, state)); break; }
                if (IsEndpoint(line, index))
                { stepDirection = -stepDirection; at = at.Date.AddDays(1).Add(line.StartTime); }
                else at = at.AddMinutes(DwellMinutes(line, index));
            }
        }
        return result.OrderBy(x => x.At).ToArray();
    }

    private static bool IsEndpoint(BusLine line, int index) => index == 0 || index == line.StopBuildingIds.Count - 1;

    private static int DwellMinutes(BusLine line, int index) => line.StopDwellMinutes.Count > index ? Math.Clamp(line.StopDwellMinutes[index], 0, 240) : 2;

    internal static DateTime NextStart(DateTime now, TimeSpan startTime)
    {
        var today = now.Date.Add(startTime);
        return today >= now ? today : today.AddDays(1);
    }

    private static double EstimateRemaining(World world, Journey journey, double speed)
    {
        var from = journey.CurrentCell;
        var route = new RoutePlanner().Find(world, from, CityBuildingService.Find(world, journey.DestinationBuildingId)!.Entrance, journey.Mode, speed);
        return route.EstimatedSeconds;
    }
}

public sealed record BusArrival(Guid LineId, string LineName, DateTime At, int PassengerCount, string State);
