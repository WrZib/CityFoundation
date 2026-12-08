using System.Text.Json.Serialization;
using Library.Models;
using Library.Population;

namespace Library.Transport;

public enum JourneyStatus { Moving, WaitingForTraffic, WaitingForBus, Blocked, Arrived }
public enum VehicleKind { Car, Bus, Ambulance, FireTruck, PoliceCar }

public sealed class Journey
{
    public Guid? OriginBuildingId { get; set; }
    public Guid DestinationBuildingId { get; set; }
    public TravelMode Mode { get; set; }
    public List<RoadCell> Route { get; set; } = new();
    public int SegmentIndex { get; set; }
    public double SegmentProgressMeters { get; set; }
    public JourneyStatus Status { get; set; } = JourneyStatus.Moving;
    public bool HasDeparted { get; set; }
    public double DistanceTravelledMeters { get; set; }
    public double TravelSeconds { get; set; }
    public long RetryAtTicks { get; set; }
    public string Problem { get; set; } = "";
    [JsonIgnore] public long NetworkRevision { get; set; } = -1;
    [JsonIgnore] public bool IsFinished => Status == JourneyStatus.Arrived;
    [JsonIgnore] public RoadCell CurrentCell => Route.Count == 0 ? default : Route[Math.Min(SegmentIndex, Route.Count - 1)];
}

public sealed class Vehicle
{
    public Guid Id { get; set; }
    public VehicleKind Kind { get; set; }
    public Guid? OwnerResidentId { get; set; }
    public Guid? TransitLineId { get; set; }
    public Guid? CurrentBuildingId { get; set; }
    public MapPosition Position { get; set; }
    public double MaximumSpeedKmH { get; set; } = 60;
    public int Capacity { get; set; } = 4;
    public int HeadingX { get; set; } = 1;
    public int HeadingY { get; set; }
    public Journey? Journey { get; set; }
    public List<Guid> PassengerIds { get; set; } = new();
    [JsonIgnore] public bool IsOnRoad => Journey is { IsFinished: false, HasDeparted: true };
}

public sealed class BusLine
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public List<Guid> StopBuildingIds { get; set; } = new();
    public Guid VehicleId { get; set; }
    public int NextStopIndex { get; set; }
    public double DwellSecondsRemaining { get; set; } = 30;
    public string Problem { get; set; } = "";
    public bool UsesDailySchedule { get; set; }
    public TimeSpan StartTime { get; set; } = TimeSpan.FromHours(6);
    public int Direction { get; set; } = 1;
    public int CurrentStopIndex { get; set; }
    public List<int> StopDwellMinutes { get; set; } = new();
    public DateTime? NextDepartureAt { get; set; }
}

public enum BusBookingStatus { Scheduled, WalkingToStop, WaitingAtStop, Onboard, Arrived, Cancelled }

public sealed class BusPassengerBooking
{
    public Guid Id { get; set; }
    public Guid LineId { get; set; }
    public Guid ResidentId { get; set; }
    public Guid BoardingStopId { get; set; }
    public Guid DestinationStopId { get; set; }
    public DateTime BoardAt { get; set; }
    public DateTime WalkStartsAt { get; set; }
    public BusBookingStatus Status { get; set; }
}

public sealed record RouteResult(IReadOnlyList<RoadCell> Cells, double DistanceMeters, double EstimatedSeconds);
