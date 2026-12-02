using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Transport;

/// <summary>Moves scheduled plane and ship trips using the simulation clock, independently of road traffic.</summary>
public sealed class ScheduledTransportSystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        foreach (var trip in world.City.ScheduledTransport.Trips.ToArray())
        {
            if (trip.Status == ScheduledTransportStatus.InTransit)
            {
                var deadPassengers = trip.PassengerIds.Where(id => world.City.Residents.FirstOrDefault(p => p.Id == id) is not { IsAlive: true }).ToArray();
                foreach (var id in deadPassengers)
                {
                    var dead = world.City.Residents.FirstOrDefault(p => p.Id == id);
                    if (dead?.CurrentScheduledTripId == trip.Id) { dead.CurrentScheduledTripId = null; dead.Activity = ResidentActivity.Deceased; }
                    trip.PassengerIds.Remove(id);
                }
                if (deadPassengers.Length > 0) { world.City.Revision++; world.City.ScheduledTransport.Touch(); }
                if (trip.PassengerIds.Count == 0) { ScheduledTransportService.Cancel(world, trip, "нет пассажиров"); continue; }
            }
            if (trip.Status == ScheduledTransportStatus.Scheduled && world.Clock.Now >= trip.DepartureAt)
                Start(world, trip);
            if (trip.Status != ScheduledTransportStatus.InTransit) continue;

            var origin = world.City.Buildings.FirstOrDefault(b => b.Id == trip.OriginTerminalId);
            var destination = world.City.Buildings.FirstOrDefault(b => b.Id == trip.DestinationTerminalId);
            if (origin is null || destination is null)
            { ScheduledTransportService.Cancel(world, trip, "аэропорт или порт недоступен"); continue; }
            if (world.Clock.Now >= trip.ArrivalAt)
            { Arrive(world, trip, destination); continue; }

            double duration = (trip.ArrivalAt - trip.DepartureAt).TotalSeconds;
            double progress = duration <= 0 ? 1 : Math.Clamp((world.Clock.Now - trip.DepartureAt).TotalSeconds / duration, 0, 1);
            if (trip.Route is null || trip.Route.Count < 2)
            { ScheduledTransportService.Cancel(world, trip, "маршрут повреждён"); continue; }
            double routeProgress = progress * (trip.Route.Count - 1);
            int segment = Math.Min((int)routeProgress, trip.Route.Count - 2);
            double local = routeProgress - segment;
            var start = trip.Route[segment]; var end = trip.Route[segment + 1];
            trip.Position = new(start.X + (end.X - start.X) * local, start.Y + (end.Y - start.Y) * local);
            var activity = trip.Mode == ScheduledTransportMode.Air ? ResidentActivity.Flying : ResidentActivity.Sailing;
            foreach (var passengerId in trip.PassengerIds)
                if (world.City.Residents.FirstOrDefault(p => p.Id == passengerId && p.IsAlive && p.CurrentScheduledTripId == trip.Id) is { } person)
                { person.Position = trip.Position; person.Activity = activity; }
        }
    }

    private static void Start(World world, ScheduledTransportTrip trip)
    {
        var origin = world.City.Buildings.FirstOrDefault(b => b.Id == trip.OriginTerminalId);
        var destination = world.City.Buildings.FirstOrDefault(b => b.Id == trip.DestinationTerminalId);
        if (origin is null || destination is null)
        { ScheduledTransportService.Cancel(world, trip, "аэропорт или порт недоступен", origin is null ? trip.OriginTerminalId : trip.DestinationTerminalId); return; }
        trip.PassengerIds.RemoveAll(id => world.City.Residents.All(p => p.Id != id || !p.IsAlive));
        if (trip.PassengerIds.Count == 0)
        { ScheduledTransportService.Cancel(world, trip, "нет пассажиров"); return; }
        trip.Status = ScheduledTransportStatus.InTransit;
        trip.Position = trip.Route.Count > 0 ? trip.Route[0] : MapPosition.Center(origin.Cell);
        foreach (var passengerId in trip.PassengerIds)
        {
            var person = world.City.Residents.First(p => p.Id == passengerId);
            person.CurrentScheduledTripId = trip.Id;
            person.CurrentBuildingId = null;
            person.Journey = null;
            person.Position = trip.Position;
            person.Activity = trip.Mode == ScheduledTransportMode.Air ? ResidentActivity.Flying : ResidentActivity.Sailing;
            person.Problem = "";
            if (person.CurrentVehicleId is { } vehicleId)
            {
                var vehicle = world.City.Vehicles.FirstOrDefault(v => v.Id == vehicleId);
                vehicle?.PassengerIds.Remove(passengerId);
                if (vehicle?.OwnerResidentId == passengerId) vehicle.Journey = null;
                person.CurrentVehicleId = null;
            }
        }
        world.City.Revision++;
        world.City.ScheduledTransport.Touch();
        world.City.Log(world.Clock.Now, $"Рейс {origin.Name} → {destination.Name}: отправление, пассажиров {trip.PassengerIds.Count}.");
    }

    private static void Arrive(World world, ScheduledTransportTrip trip, CityBuilding destination)
    {
        trip.Status = ScheduledTransportStatus.Arrived;
        // Put passengers at the road entrance so PopulationSystem can resume their commute immediately.
        trip.Position = MapPosition.Center(destination.Entrance);
        foreach (var passengerId in trip.PassengerIds)
        {
            var person = world.City.Residents.FirstOrDefault(p => p.Id == passengerId && p.CurrentScheduledTripId == trip.Id);
            if (person is null) continue;
            person.CurrentScheduledTripId = null;
            person.CurrentBuildingId = destination.Id;
            person.Position = trip.Position;
            person.Journey = null;
            person.CurrentVehicleId = null;
            person.Activity = ResidentActivity.WaitingForActivity;
            person.Problem = "";
        }
        world.City.Revision++;
        world.City.ScheduledTransport.Touch();
        world.City.Log(world.Clock.Now, $"Рейс прибыл в {destination.Name}; пассажиров {trip.PassengerIds.Count}.");
    }
}
