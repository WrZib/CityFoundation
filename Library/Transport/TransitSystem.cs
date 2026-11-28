using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Transport;

/// <summary>A basic circular bus line stops at building entrances and boards only waiting passengers.</summary>
public sealed class TransitSystem : ISimulationSystem
{
    private readonly JourneyService journeys = new();

    public static BusLine? FindLine(World world, Guid? from, Guid to) =>
        world.Clock.Now.Hour is >= 6 and < 22 && from != null ? world.City.BusLines.FirstOrDefault(line =>
            line.StopBuildingIds.Contains(from.Value) && line.StopBuildingIds.Contains(to) && line.StopBuildingIds.Count >= 2 &&
            world.City.Vehicles.Any(v => v.Id == line.VehicleId)) : null;

    public static BusLine CreateLine(World world, IEnumerable<Guid> stopIds)
    {
        var stops = stopIds.Distinct().ToList();
        if (stops.Count < 2 || stops.Any(id => CityBuildingService.Find(world, id) is null))
            throw new InvalidOperationException("Для автобуса нужны как минимум два существующих здания с остановками.");
        var planner = new RoutePlanner();
        for (int i = 0; i < stops.Count; i++)
            if (planner.Find(world, CityBuildingService.Find(world, stops[i])!.Entrance,
                CityBuildingService.Find(world, stops[(i + 1) % stops.Count])!.Entrance, TravelMode.Bus, 50).Cells.Count == 0)
                throw new InvalidOperationException($"Нет автомобильного пути от «{CityBuildingService.Find(world, stops[i])!.Name}» до «{CityBuildingService.Find(world, stops[(i + 1) % stops.Count])!.Name}». Автобусу нужен замкнутый маршрут через все здания. Соедините дороги и проверьте одностороннее движение.");
        var line = new BusLine { Id = world.City.NewId(), Name = $"Маршрут {world.City.BusLines.Count + 1}", StopBuildingIds = stops, NextStopIndex = 1 };
        var first = CityBuildingService.Find(world, stops[0])!;
        var bus = new Vehicle { Id = world.City.NewId(), Kind = VehicleKind.Bus, TransitLineId = line.Id,
            CurrentBuildingId = first.Id, Position = MapPosition.Center(first.Entrance), MaximumSpeedKmH = 50, Capacity = 16 };
        line.VehicleId = bus.Id; world.City.BusLines.Add(line); world.City.Vehicles.Add(bus); world.City.Revision++;
        world.City.Log(world.Clock.Now, $"Запущен автобус: {line.Name}, остановок {stops.Count}.");
        return line;
    }

    public void Update(World world, TimeSpan gameTimeStep)
    {
        foreach (var line in world.City.BusLines)
        {
            var bus = world.City.Vehicles.FirstOrDefault(v => v.Id == line.VehicleId);
            if (bus is null) { line.Problem = "Автобус отсутствует."; continue; }
            line.StopBuildingIds.RemoveAll(id => CityBuildingService.Find(world, id) is null);
            if (bus.Journey is { IsFinished: false } moving)
            {
                if (CityBuildingService.Find(world, moving.DestinationBuildingId) is null && line.StopBuildingIds.Count > 0)
                    JourneyService.Retarget(moving, line.StopBuildingIds[0]);
                line.Problem = moving.Problem; continue;
            }
            if (bus.Journey is { IsFinished: true } arrived)
            {
                bus.CurrentBuildingId = arrived.DestinationBuildingId; bus.Journey = null;
                line.DwellSecondsRemaining = 30;
                int index = line.StopBuildingIds.IndexOf(arrived.DestinationBuildingId);
                line.NextStopIndex = line.StopBuildingIds.Count == 0 ? 0 : (index + 1) % line.StopBuildingIds.Count;
            }
            if (bus.CurrentBuildingId is { } stop)
            {
                foreach (var passengerId in bus.PassengerIds.ToArray())
                {
                    var person = world.City.Residents.FirstOrDefault(p => p.Id == passengerId);
                    if (person is null || !person.IsAlive) { bus.PassengerIds.Remove(passengerId); continue; }
                    if (person.Journey?.DestinationBuildingId != stop && line.StopBuildingIds.Contains(person.Journey?.DestinationBuildingId ?? Guid.Empty) &&
                        line.StopBuildingIds.Count >= 2) continue;
                    bus.PassengerIds.Remove(passengerId); person.CurrentVehicleId = null;
                    person.CurrentBuildingId = stop; person.Position = bus.Position;
                    if (person.Journey != null) person.Journey.Status = JourneyStatus.Arrived;
                    person.Problem = ""; person.Activity = ResidentActivity.AtHome;
                }
                bool serviceHours = world.Clock.Now.Hour is >= 6 and < 22;
                if (serviceHours && line.StopBuildingIds.Count >= 2)
                {
                    foreach (var person in world.City.Residents.Where(p => p.IsAlive && p.CurrentVehicleId is null &&
                        p.Journey is { Status: JourneyStatus.WaitingForBus } trip && trip.OriginBuildingId == stop &&
                        line.StopBuildingIds.Contains(trip.DestinationBuildingId)))
                    {
                        if (bus.PassengerIds.Count >= bus.Capacity) break;
                        bus.PassengerIds.Add(person.Id); person.CurrentVehicleId = bus.Id; person.CurrentBuildingId = null;
                        person.Position = bus.Position; person.Activity = ResidentActivity.RidingBus; person.Problem = "";
                    }
                }
                if (line.StopBuildingIds.Count < 2)
                { line.Problem = "Для работы линии осталось недостаточно остановок."; continue; }
                if (!serviceHours && bus.PassengerIds.Count == 0) continue;
                line.DwellSecondsRemaining -= gameTimeStep.TotalSeconds;
                if (line.DwellSecondsRemaining > 0) continue;
                line.NextStopIndex %= line.StopBuildingIds.Count;
                bus.Journey = journeys.Create(world, stop, line.StopBuildingIds[line.NextStopIndex], bus.Position, TravelMode.Bus, bus.MaximumSpeedKmH);
                line.Problem = bus.Journey.Problem;
            }
        }
    }
}
