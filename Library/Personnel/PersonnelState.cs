using System.Text.Json.Serialization;
using Library.Population;

namespace Library.Personnel;

/// <summary>Organization and staffing data. Occupancy is read from Resident.Employment.</summary>
public sealed class PersonnelState
{
    public List<ProductionAssociation> Associations { get; set; } = new();
    public List<Organization> Organizations { get; set; } = new();
    public List<OrganizationSite> Sites { get; set; } = new();
    public List<Department> Departments { get; set; } = new();
    public List<Division> Divisions { get; set; } = new();
    public List<JobPosition> Jobs { get; set; } = new();
    public List<StaffPosition> Positions { get; set; } = new();
    public List<Vacancy> Vacancies { get; set; } = new();
    public List<PersonnelDecision> History { get; set; } = new();

    [JsonIgnore] public long Revision { get; private set; }
    [JsonIgnore] public long StructureRevision { get; private set; }

    internal void Touch(bool structure = false)
    {
        Revision++;
        if (structure) StructureRevision++;
    }
}

/// <summary>An association groups independently staffed organizations.</summary>
public sealed record ProductionAssociation(Guid Id, string Name);

/// <summary>An employer may operate multiple existing city buildings.</summary>
public sealed record Organization(Guid Id, string Name, Guid? AssociationId);

/// <summary>A staffed workplace on the city map.</summary>
public sealed record OrganizationSite(Guid Id, Guid OrganizationId, Guid BuildingId, string Name);

/// <summary>A functional branch of an organization.</summary>
public sealed record Department(Guid Id, Guid OrganizationId, string Name);

/// <summary>A department subdivision to which staffing positions belong.</summary>
public sealed record Division(Guid Id, Guid DepartmentId, string Name);

public enum JobRole { General, Director, WorkshopLead, Technologist, Spinner, Weaver, Seamster, Storekeeper, Doctor, Paramedic, Firefighter, PoliceOfficer }
public enum EmploymentSource { Ordinary, Manual, Automatic, Existing }

/// <summary>Qualifications needed for a position, independent of the building's requirements.</summary>
public sealed record JobRequirements(EducationLevel MinimumEducation)
{
    public bool Accepts(Resident resident) => resident.Education.Level >= MinimumEducation;
}

/// <summary>A job defines a professional role and its qualifications within an organization.</summary>
public sealed record JobPosition(Guid Id, Guid OrganizationId, string Name, JobRole Role, JobRequirements Requirements);

/// <summary>One staffing seat, assigned to a workplace and a division.</summary>
public sealed record StaffPosition(Guid Id, Guid SiteId, Guid DivisionId, Guid JobId);

/// <summary>A seat's hiring policy. An occupied seat is unavailable regardless of the policy.</summary>
public sealed record Vacancy(Guid StaffPositionId, bool IsOpen, bool AutoFill);

public enum PersonnelAction { Adopted, Hired, Transferred, Released }

/// <summary>Historical names survive deletion of the organization, job or site.</summary>
public sealed record PersonnelDecision(DateTime Date, PersonnelAction Action, Guid ResidentId, string ResidentName,
    Guid OrganizationId, string OrganizationName, string SiteName, string JobName, string Reason,
    Guid? PreviousOrganizationId = null, string? PreviousAssignment = null);
