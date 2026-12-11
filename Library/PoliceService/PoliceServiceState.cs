using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.PoliceService
{
    public enum PoliceFacilityType
    {
        PolicePost,
        PoliceDepartment,
        SwatBase,
        CorrectionalFacility
    }

    public enum PoliceVehicleType
    {
        PatrolCar,
        SwatVan,
        PrisonTransport
    }

    public enum PoliceUnitStatus
    {
        Idle,
        EnRoute,
        OnScene,
        Returning
    }

    public enum PoliceIncidentType
    {
        Disturbance,
        Theft,
        ArmedThreat,
        Riot
    }

    public enum PoliceIncidentSeverity
    {
        Low,
        Medium,
        High
    }

    public enum PoliceIncidentStatus
    {
        Reported,
        Dispatched,
        InProgress,
        Resolved,
        Cancelled
    }

    public sealed class PoliceServiceState
    {
        public List<PoliceFacility> Facilities { get; set; } = new();
        public List<PoliceUnit> Units { get; set; } = new();
        public List<PoliceIncident> Incidents { get; set; } = new();
        public List<PoliceInmate> Inmates { get; set; } = new();
        public bool AutoGenerateIncidents { get; set; } = true;
        public DateTime? LastAutoIncidentAt { get; set; }
        public long Revision { get; set; }
        public long LastProcessedMinute { get; set; } = -1;
        public void Touch() => Revision++;
    }

    public sealed class PoliceFacility
    {
        public Guid BuildingId { get; set; }
        public PoliceFacilityType Type { get; set; }
        public int VehicleCapacity { get; set; }
        public int StaffCapacity { get; set; }
        public int InmateCapacity { get; set; }
        public List<Guid> UnitIds { get; set; } = new();
        public PoliceFacilityStats Stats { get; set; } = new();
        public List<PoliceHistoryEntry> History { get; set; } = new();
    }

    public sealed class PoliceFacilityStats
    {
        public long IncidentsResolved { get; set; }
        public long SuspectsDetained { get; set; }
        public long InmatesReleased { get; set; }
    }

    public sealed class PoliceHistoryEntry
    {
        public DateTime Date { get; set; }
        public string Message { get; set; } = "";
    }

    public sealed class PoliceUnit
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid FacilityBuildingId { get; set; }
        public Guid VehicleId { get; set; }
        public PoliceVehicleType VehicleType { get; set; }
        public PoliceUnitStatus Status { get; set; } = PoliceUnitStatus.Idle;
        public Guid? CurrentIncidentId { get; set; }
    }

    public sealed class PoliceIncident
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid TargetBuildingId { get; set; }
        public string TargetBuildingName { get; set; } = "";
        public PoliceIncidentType Type { get; set; }
        public PoliceIncidentSeverity Severity { get; set; }
        public PoliceIncidentStatus Status { get; set; } = PoliceIncidentStatus.Reported;
        public DateTime CreatedAt { get; set; }
        public DateTime? ResolvedAt { get; set; }
        public double RequiredWork { get; set; }
        public double CompletedWork { get; set; }
        public int SuspectsCount { get; set; }
        public List<Guid> AssignedUnitIds { get; set; } = new();

        public bool IsTerminal => Status is PoliceIncidentStatus.Resolved or PoliceIncidentStatus.Cancelled;
        public double ProgressPercent => RequiredWork <= 0 ? 100 : Math.Clamp(CompletedWork / RequiredWork * 100.0, 0, 100);
    }

    public sealed class PoliceInmate
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid FacilityBuildingId { get; set; }
        public string Offense { get; set; } = "";
        public DateTime AdmittedAt { get; set; }
        public DateTime ReleaseAt { get; set; }
        public bool IsReleased { get; set; }
    }

}
