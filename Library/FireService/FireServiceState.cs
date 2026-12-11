using Library.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Library.FireService
{
    public sealed class FireServiceState
    {
        public List<FireStation> Stations { get; set; } = new();
        public List<FireCrew> Crews { get; set; } = new();
        public List<FireIncident> Incidents { get; set; } = new();
        public bool AutoGenerateIncidents { get; set; } = true;
        public long LastProcessedMinute { get; set; }

        [JsonIgnore] public long Revision { get; private set; }
        internal void Touch() => Revision++;
    }

    public sealed class FireStation
    {
        public Guid BuildingId { get; set; }
        public FireStationType Type { get; set; }
        public int VehicleCapacity { get; set; }
        public int StaffCapacity { get; set; }
        public List<Guid> CrewIds { get; set; } = new();
        public FireStationStats Stats { get; set; } = new();
        public List<FireServiceEvent> History { get; set; } = new();
    }

    public sealed class FireCrew
    {
        public Guid Id { get; set; }
        public Guid StationBuildingId { get; set; }
        public Guid VehicleId { get; set; }
        public FireVehicleType VehicleType { get; set; }
        public FireCrewStatus Status { get; set; } = FireCrewStatus.Idle;
        public Guid? CurrentIncidentId { get; set; }

        [JsonIgnore] public bool IsAvailable => Status == FireCrewStatus.Idle && CurrentIncidentId is null;
    }

    public sealed class FireIncident
    {
        public Guid Id { get; set; }
        public FireIncidentType Type { get; set; }
        public FireIncidentSeverity Severity { get; set; }
        public Guid TargetBuildingId { get; set; }
        public string TargetBuildingName { get; set; } = "";
        public RoadCell Location { get; set; }
        public FireIncidentStatus Status { get; set; } = FireIncidentStatus.Reported;
        public double Progress { get; set; }
        public double RequiredWork { get; set; } = 100;
        public List<Guid> AssignedCrewIds { get; set; } = new();
        public DateTime CreatedAt { get; set; }
        public DateTime? ResolvedAt { get; set; }

        [JsonIgnore] public bool IsTerminal => Status is FireIncidentStatus.Resolved or FireIncidentStatus.Cancelled;
        [JsonIgnore] public double ProgressPercent => RequiredWork <= 0 ? 100 : Math.Clamp(Progress / RequiredWork * 100.0, 0, 100);
    }

    public sealed class FireStationStats
    {
        public long IncidentsResolved { get; set; }
        public long FiresExtinguished { get; set; }
        public long RescuesCompleted { get; set; }
    }

    public sealed record FireServiceEvent(DateTime Date, string Message);

    public enum FireStationType { FirePost, FireStation, EmercomCenter }
    public enum FireVehicleType { Tanker, LadderTruck, RescueUnit, CommandVehicle, HazmatUnit }
    public enum FireSpecialization { Firefighter, Rescuer, FireOfficer }
    public enum FireIncidentType { ResidentialFire, HighRiseFire, IndustrialAccident, ChemicalHazard }
    public enum FireIncidentSeverity { Low, Medium, High }
    public enum FireIncidentStatus { Reported, Dispatched, InProgress, Resolved, Cancelled }
    public enum FireCrewStatus { Idle, EnRoute, OnScene, Returning }
}
