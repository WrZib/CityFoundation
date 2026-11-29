using Library.Models;
using Library.Population;

namespace Library.Personnel;

/// <summary>Maintains managed staffing without owning a second employment registry.</summary>
public sealed partial class PersonnelService
{
    public void SetVacancy(World world, Guid seatId, bool open, bool autoFill)
    {
        var state = world.City.Personnel;
        Require(state.Positions, p => p.Id == seatId, "Штатное место");
        int index = state.Vacancies.FindIndex(v => v.StaffPositionId == seatId);
        var policy = new Vacancy(seatId, open, open && autoFill);
        if (state.Vacancies[index] == policy) return;
        state.Vacancies[index] = policy;
        state.Touch();
    }

    public void Hire(World world, Guid residentId, Guid seatId) => Appoint(world, residentId, seatId, false);
    public void Transfer(World world, Guid residentId, Guid seatId) => Appoint(world, residentId, seatId, true);

    public void Dismiss(World world, Guid residentId)
    {
        var resident = Require(world.City.Residents, r => r.Id == residentId, "Работник");
        if (resident.Employment?.StaffPositionId is not Guid seatId)
            throw new InvalidOperationException("Выберите сотрудника управляемой площадки.");
        var roster = new StaffingIndex(world.City.Personnel);
        if (roster.Find(seatId) == null)
            throw new InvalidOperationException("Штатное место уже снято.");
        SetVacancy(world, seatId, true, false);
        Release(world, resident, "Увольнение по решению пользователя", roster);
    }

    private static void Appoint(World world, Guid residentId, Guid seatId, bool transfer)
    {
        var person = Require(world.City.Residents, r => r.Id == residentId, "Житель");
        var roster = new StaffingIndex(world.City.Personnel);
        var seat = roster.Find(seatId) ?? throw new InvalidOperationException("Выберите действующее штатное место.");
        var workplace = Require(world.City.Buildings, b => b.Id == seat.Site.BuildingId, "Предприятие");
        var problem = CandidateProblem(world, person, seat, workplace, roster,
            world.City.Residents.Where(r => r.IsAlive && r.Employment != null).ToLookup(r => r.Employment!.WorkplaceId), transfer);
        if (problem != null) throw new InvalidOperationException(problem);
        Assign(world, person, seat, EmploymentSource.Manual, roster);
    }

    public IReadOnlyList<CandidateAssessment> AssessCandidates(World world, Guid seatId)
    {
        var roster = new StaffingIndex(world.City.Personnel);
        var seat = roster.Find(seatId);
        var workplace = world.City.Buildings.FirstOrDefault(b => b.Id == seat?.Site.BuildingId);
        if (seat == null || workplace == null) return Array.Empty<CandidateAssessment>();
        var workers = world.City.Residents.Where(r => r.IsAlive && r.Employment != null).ToLookup(r => r.Employment!.WorkplaceId);
        return world.City.Residents.Where(r => r.IsAlive && r.Employment?.StaffPositionId != seatId)
            .Select(r => new CandidateAssessment(r.Id, r.Name, r.AgeAt(world.Clock.Now), r.Education.Level,
                r.Employment?.WorkplaceId, CandidateProblem(world, r, seat, workplace, roster, workers, r.Employment != null)))
            .OrderBy(r => r.Problem != null).ThenBy(r => r.Name).ThenBy(r => r.ResidentId).ToArray();
    }

    private static string? CandidateProblem(World world, Resident person, StaffingSeat seat, CityBuilding workplace,
        StaffingIndex roster, ILookup<Guid, Resident> employees, bool transfer)
    {
        var basicProblem = Eligibility(person, world.Clock.Now, workplace.RequiredEducation, seat.Job.Requirements);
        if (basicProblem != null) return basicProblem;
        if (person.Employment != null && !transfer) return "У жителя есть работа. Используйте перевод.";
        if (person.Employment == null && transfer) return "У жителя нет работы для перевода.";
        if (person.Employment?.StaffPositionId == seat.Position.Id ||
            employees[workplace.Id].Any(r => r.Employment!.StaffPositionId == seat.Position.Id))
            return "Штатное место уже занято.";
        if (!roster.Policies[seat.Position.Id].IsOpen) return "Сначала откройте вакансию.";
        if (employees[workplace.Id].Count(r => r.Id != person.Id) >= workplace.Capacity)
            return "Предприятие достигло предельной вместимости.";
        if (person.Employment?.WorkplaceId == workplace.Id) return null;

        var home = CityBuildingService.Find(world, world.City.Households.FirstOrDefault(h => h.Id == person.HouseholdId)?.HomeId);
        if (home == null || world.RoadNetwork.FindShortestRoute(home.Entrance, workplace.Entrance, TravelMode.Pedestrian).Count == 0)
            return "От жилья до предприятия нет пешеходного маршрута.";
        return null;
    }

    internal static string? Eligibility(Resident person, DateTime date, EducationLevel buildingEducation, JobRequirements? job = null)
    {
        if (!person.IsAlive) return "Житель умер.";
        int age = person.AgeAt(date);
        if (age < 18) return "Жителю меньше 18 лет.";
        if (age >= 65) return "Житель достиг пенсионного возраста.";
        if (person.Education.SchoolId != null) return "Житель зачислен на обучение.";
        if (person.Education.Level < buildingEducation || job?.Accepts(person) == false)
            return "Образование не соответствует требованиям предприятия или должности.";
        return null;
    }

    internal static void Assign(World world, Resident person, StaffingSeat seat, EmploymentSource source, StaffingIndex roster)
    {
        var previous = person.Employment;
        var oldSeat = roster.Find(previous?.StaffPositionId);
        var oldLabel = oldSeat != null ? $"{oldSeat.Organization.Name} / {oldSeat.Site.Name} / {oldSeat.Job.Name}" :
            CityBuildingService.Find(world, previous?.WorkplaceId)?.Name;
        if (previous?.WorkplaceId != seat.Site.BuildingId)
            person.Employment = new EmploymentRecord { WorkplaceId = seat.Site.BuildingId, HiredOn = world.Clock.Now.Date };

        person.Employment!.StaffPositionId = seat.Position.Id;
        person.Employment.Source = source;
        Record(world, person, seat, previous == null ? PersonnelAction.Hired : PersonnelAction.Transferred,
            source == EmploymentSource.Automatic ? "Автоматический подбор" :
            previous == null ? "Ручное назначение" : "Перевод", oldSeat?.Organization.Id, oldLabel);
        world.City.Personnel.Touch();
        world.City.Log(world.Clock.Now, $"{person.Name}: {seat.Job.Name}, {seat.Site.Name}.");
    }

    /// <summary>All termination paths clear the same contract and record managed departures once.</summary>
    internal static void Release(World world, Resident person, string reason, StaffingIndex? roster = null)
    {
        var employment = person.Employment;
        if (employment?.StaffPositionId is Guid seatId)
        {
            roster ??= new StaffingIndex(world.City.Personnel);
            if (roster.Find(seatId) is { } seat)
                Record(world, person, seat, PersonnelAction.Released, reason);
            world.City.Personnel.Touch();
        }
        person.Employment = null;
    }

    internal static void RemoveSite(World world, Guid buildingId)
    {
        var state = world.City.Personnel;
        var site = state.Sites.FirstOrDefault(s => s.BuildingId == buildingId);
        if (site == null) return;
        var roster = new StaffingIndex(state);
        foreach (var resident in world.City.Residents.Where(r => r.Employment?.WorkplaceId == buildingId))
            Release(world, resident, "Снос предприятия", roster);
        var seats = state.Positions.Where(p => p.SiteId == site.Id).Select(p => p.Id).ToHashSet();
        state.Vacancies.RemoveAll(v => seats.Contains(v.StaffPositionId));
        state.Positions.RemoveAll(p => p.SiteId == site.Id);
        state.Sites.Remove(site);
        state.Touch(true);
    }

    private static void Record(World world, Resident person, StaffingSeat seat, PersonnelAction action, string reason,
        Guid? previousOrganizationId = null, string? previousAssignment = null)
    {
        var history = world.City.Personnel.History;
        history.Add(new(world.Clock.Now, action, person.Id, person.Name, seat.Organization.Id, seat.Organization.Name,
            seat.Site.Name, seat.Job.Name, reason, previousOrganizationId, previousAssignment));
        if (history.Count > HistoryLimit) history.RemoveAt(0);
    }

    public StaffingSummary Describe(World world, Guid organizationId)
    {
        var state = world.City.Personnel;
        var departments = state.Departments.Where(d => d.OrganizationId == organizationId).Select(d => d.Id).ToHashSet();
        var sites = state.Sites.Where(s => s.OrganizationId == organizationId).Select(s => s.Id).ToHashSet();
        var roster = new StaffingIndex(state);
        var occupied = world.City.Residents.Where(r => r.IsAlive && r.Employment?.StaffPositionId != null)
            .ToDictionary(r => r.Employment!.StaffPositionId!.Value);
        var seats = roster.Seats.Values.Where(p => sites.Contains(p.Site.Id))
            .Select(p => new StaffingRow(p.Position, p.Site, p.Division, p.Job, roster.Policies[p.Position.Id],
                occupied.GetValueOrDefault(p.Position.Id))).ToArray();
        return new(sites.Count, departments.Count, state.Divisions.Count(d => departments.Contains(d.DepartmentId)), seats);
    }

    /// <summary>Returns actual on-shift labor once for all requested workplaces.</summary>
    public static IEnumerable<WorkingEmployee> WorkingAt(World world, IReadOnlySet<Guid> workplaceIds)
    {
        if (workplaceIds.Count == 0) yield break;
        var roster = new StaffingIndex(world.City.Personnel);
        foreach (var person in world.City.Residents)
        {
            if (!person.IsAlive || person.Activity != ResidentActivity.Working ||
                person.Employment is not { StaffPositionId: Guid seatId } job ||
                person.CurrentBuildingId != job.WorkplaceId || !workplaceIds.Contains(job.WorkplaceId) ||
                !person.Schedule.IsWeekday(world.Clock.Now) || world.Clock.Now.Hour < 8 ||
                world.Clock.Now.TimeOfDay.TotalHours < person.Schedule.DepartureHour ||
                world.Clock.Now.TimeOfDay.TotalHours >= person.Schedule.WorkEndHour ||
                !roster.Seats.TryGetValue(seatId, out var seat) || seat.Site.BuildingId != job.WorkplaceId ||
                Eligibility(person, world.Clock.Now, EducationLevel.None, seat.Job.Requirements) != null)
                continue;
            yield return new(person.Id, job.WorkplaceId, seat.Job.Role);
        }
    }
}

public sealed record CandidateAssessment(Guid ResidentId, string Name, int Age, EducationLevel Education, Guid? WorkplaceId, string? Problem);

public sealed record StaffingRow(StaffPosition Position, OrganizationSite Site, Division Division, JobPosition Job,
    Vacancy Vacancy, Resident? Worker);

public sealed record StaffingSummary(int Sites, int Departments, int Divisions, IReadOnlyList<StaffingRow> Seats)
{
    public int Occupied => Seats.Count(seat => seat.Worker != null);
    public int Free => Seats.Count - Occupied;
    public int Open => Seats.Count(seat => seat.Worker == null && seat.Vacancy.IsOpen);
    public double StaffingPercent => Seats.Count == 0 ? 0 : 100.0 * Occupied / Seats.Count;
}

public sealed record WorkingEmployee(Guid ResidentId, Guid WorkplaceId, JobRole Role);

internal sealed record StaffingSeat(StaffPosition Position, OrganizationSite Site, Organization Organization,
    JobPosition Job, Division Division);

/// <summary>Transient indexing for one assignment pass, read-only query or command.</summary>
internal sealed class StaffingIndex
{
    private readonly ILookup<Guid, StaffingSeat> byBuilding;
    public IReadOnlyDictionary<Guid, StaffingSeat> Seats { get; }
    public IReadOnlyDictionary<Guid, Vacancy> Policies { get; }
    public IReadOnlySet<Guid> Buildings { get; }

    public StaffingIndex(PersonnelState state)
    {
        var sites = state.Sites.ToDictionary(s => s.Id);
        var organizations = state.Organizations.ToDictionary(o => o.Id);
        var jobs = state.Jobs.ToDictionary(j => j.Id);
        var divisions = state.Divisions.ToDictionary(d => d.Id);
        Seats = state.Positions.ToDictionary(p => p.Id,
            p => new StaffingSeat(p, sites[p.SiteId], organizations[sites[p.SiteId].OrganizationId], jobs[p.JobId], divisions[p.DivisionId]));
        Policies = state.Vacancies.ToDictionary(v => v.StaffPositionId);
        byBuilding = Seats.Values.OrderBy(p => p.Position.Id).ToLookup(p => p.Site.BuildingId);
        Buildings = sites.Values.Select(s => s.BuildingId).ToHashSet();
    }

    public StaffingSeat? Find(Guid? id) => id is Guid seatId ? Seats.GetValueOrDefault(seatId) : null;

    public StaffingSeat? FindAutomaticSeat(Guid buildingId, Resident resident, HashSet<Guid> occupied) =>
        byBuilding[buildingId].FirstOrDefault(p => !occupied.Contains(p.Position.Id) &&
            Policies[p.Position.Id] is { IsOpen: true, AutoFill: true } && p.Job.Requirements.Accepts(resident));
}
