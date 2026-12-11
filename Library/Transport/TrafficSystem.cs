using Library.Incidents;
using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Transport;

/// <summary>Directional cell reservations prevent overtaking through occupied cells and serialize junction access.</summary>
public sealed class TrafficSystem : ISimulationSystem
{
    private readonly JourneyService journeys = new();
    private readonly record struct Lane(RoadCell Cell, int Dx, int Dy);

    public void Update(World world, TimeSpan gameTimeStep)
    {
        var reservations = new Dictionary<Lane, Guid>();
        var vehicles = world.City.Vehicles.Where(v => v.Journey is { IsFinished: false }).ToArray();
        var incidents = world.City.Incidents;
        var obstructions = incidents.Breakdowns.Count == 0 ? Array.Empty<MapPosition>() : world.City.Vehicles
            .Where(vehicle => incidents.IsBroken(vehicle.Id)).Select(vehicle => vehicle.Position).ToArray();
        Func<MapPosition, double>? speedMultiplier = obstructions.Length == 0 ? null : SpeedNearBreakdown;
        foreach (var vehicle in vehicles)
            if (vehicle.IsOnRoad && !incidents.IsBroken(vehicle.Id)) Reserve(vehicle);
        foreach (var vehicle in vehicles.OrderBy(v => v.Journey!.Route.Count - v.Journey.SegmentIndex).ThenBy(v => v.Id))
        {
            var trip = vehicle.Journey!;
            if (incidents.IsBroken(vehicle.Id))
            {
                trip.Status = JourneyStatus.Blocked;
                trip.Problem = "Машина сломана. Ожидание ремонта.";
                trip.NetworkRevision = -1;
                SyncOwner(vehicle);
                continue;
            }
            foreach (var key in reservations.Where(p => p.Value == vehicle.Id).Select(p => p.Key).ToArray()) reservations.Remove(key);
            if (!journeys.EnsureRoute(world, trip, vehicle.MaximumSpeedKmH)) { if (trip.HasDeparted) Reserve(vehicle); SyncOwner(vehicle); continue; }
            if (trip.Route.Count > 1 && !trip.HasDeparted)
            {
                var from = trip.CurrentCell; var to = trip.Route[trip.SegmentIndex + 1];
                if (!Available(from, to.X - from.X, to.Y - from.Y, vehicle.Id))
                { trip.Status = JourneyStatus.WaitingForTraffic; trip.Problem = "Ожидание выезда на дорогу."; SyncOwner(vehicle); continue; }
            }
            double previousDistance = trip.DistanceTravelledMeters;
            vehicle.Position = journeys.Advance(world, trip, vehicle.Position, gameTimeStep, vehicle.MaximumSpeedKmH,
                (from, to) => Available(to, to.X - from.X, to.Y - from.Y, vehicle.Id), speedMultiplier);
            if (trip.DistanceTravelledMeters > previousDistance && trip.Route.Count >= 2)
            {
                int index = Math.Min(trip.SegmentIndex, trip.Route.Count - 2);
                vehicle.HeadingX = trip.Route[index + 1].X - trip.Route[index].X;
                vehicle.HeadingY = trip.Route[index + 1].Y - trip.Route[index].Y;
            }
            if (trip.HasDeparted) vehicle.CurrentBuildingId = null;
            if (trip.IsFinished) vehicle.CurrentBuildingId = trip.DestinationBuildingId;
            else if (trip.HasDeparted) Reserve(vehicle);
            SyncOwner(vehicle);
        }

        double SpeedNearBreakdown(MapPosition position)
        {
            foreach (var obstruction in obstructions)
            {
                double dx = position.X - obstruction.X, dy = position.Y - obstruction.Y;
                if (dx * dx + dy * dy <= IncidentService.BreakdownRadius * IncidentService.BreakdownRadius)
                    return 1.0 / IncidentService.BreakdownSlowdown;
            }
            return 1;
        }

        bool Available(RoadCell cell, int dx, int dy, Guid id)
        {
            bool junction = world.RoadNetwork.Roads.TryGetValue(cell, out var road) && road.Axis == RoadAxis.Cross;
            return !reservations.Any(p => p.Key.Cell == cell && p.Value != id && (junction || p.Key.Dx == dx && p.Key.Dy == dy));
        }
        void Reserve(Vehicle vehicle)
        {
            var trip = vehicle.Journey!;
            if (trip.Route.Count == 0) return;
            var from = trip.CurrentCell;
            var to = trip.SegmentIndex + 1 < trip.Route.Count ? trip.Route[trip.SegmentIndex + 1] : from;
            int dx = to.X - from.X, dy = to.Y - from.Y;
            reservations[new(from, dx, dy)] = vehicle.Id;
            if (trip.SegmentProgressMeters > .000001) reservations[new(to, dx, dy)] = vehicle.Id;
        }
        void SyncOwner(Vehicle vehicle)
        {
            var trip = vehicle.Journey!;
            if (vehicle.OwnerResidentId is { } ownerId && world.City.Residents.FirstOrDefault(r => r.Id == ownerId && r.IsAlive) is { } owner)
            {
                owner.Position = vehicle.Position;
                if (trip.HasDeparted) owner.CurrentBuildingId = null;
                if (trip.IsFinished)
                { owner.CurrentBuildingId = trip.DestinationBuildingId; owner.CurrentVehicleId = null; owner.Problem = ""; }
                else { owner.Activity = trip.Status == JourneyStatus.Blocked ? ResidentActivity.Blocked : ResidentActivity.Driving; owner.Problem = trip.Problem; }
            }
            foreach (var passenger in world.City.Residents.Where(p => vehicle.PassengerIds.Contains(p.Id) && p.IsAlive))
            { passenger.Position = vehicle.Position; passenger.Activity = ResidentActivity.RidingBus; passenger.Problem = trip.Problem; }
        }
    }
}
