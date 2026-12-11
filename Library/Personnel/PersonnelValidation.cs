using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Personnel;

internal static class PersonnelValidation
{
    internal static void Validate(World world, IReadOnlyDictionary<Guid, CityBuilding> buildings)
    {
        var state = world.City.Personnel;
        if (state == null) throw Invalid("Кадровые данные отсутствуют.");
        var ids = new HashSet<Guid>();
        var associations = Index(state.Associations, a => a.Id);
        var organizations = Index(state.Organizations, o => o.Id);
        var sites = Index(state.Sites, s => s.Id);
        var departments = Index(state.Departments, d => d.Id);
        var divisions = Index(state.Divisions, d => d.Id);
        var jobs = Index(state.Jobs, j => j.Id);
        var seats = Index(state.Positions, p => p.Id, PersonnelService.SeatLimit);

        if (associations.Values.Any(a => !PersonnelService.ValidName(a.Name)) ||
            organizations.Values.Any(o => !PersonnelService.ValidName(o.Name) ||
                o.AssociationId is Guid associationId && !associations.ContainsKey(associationId)))
            throw Invalid("Неверное объединение или организация.");

        var managed = new HashSet<Guid>();
        foreach (var site in sites.Values)
        {
            if (!PersonnelService.ValidName(site.Name) || !organizations.ContainsKey(site.OrganizationId) ||
                !buildings.TryGetValue(site.BuildingId, out var building) ||
                (building.Kind != BuildingKind.Workplace && building.Kind != BuildingKind.MedicalClinic && building.Kind != BuildingKind.MedicalHospital) ||
                !managed.Add(site.BuildingId))
                throw Invalid("Площадка должна соответствовать одному предприятию своей организации.");
        }

        if (departments.Values.Any(d => !PersonnelService.ValidName(d.Name) || !organizations.ContainsKey(d.OrganizationId)) ||
            divisions.Values.Any(d => !PersonnelService.ValidName(d.Name) || !departments.ContainsKey(d.DepartmentId)) ||
            jobs.Values.Any(j => !PersonnelService.ValidName(j.Name) || !organizations.ContainsKey(j.OrganizationId) ||
                !Enum.IsDefined(j.Role) || j.Requirements == null || !Enum.IsDefined(j.Requirements.MinimumEducation)))
            throw Invalid("Неверная структура подразделений или требования должности.");

        var siteSize = new Dictionary<Guid, int>();
        foreach (var seat in seats.Values)
        {
            if (!sites.TryGetValue(seat.SiteId, out var site) || !divisions.TryGetValue(seat.DivisionId, out var division) ||
                !jobs.TryGetValue(seat.JobId, out var job) || site.OrganizationId != job.OrganizationId ||
                site.OrganizationId != departments[division.DepartmentId].OrganizationId)
                throw Invalid("Площадка, отдел и должность штатного места должны входить в одну организацию.");
            int count = siteSize.GetValueOrDefault(site.Id) + 1;
            if (count > buildings[site.BuildingId].Capacity) throw Invalid("Штат превышает вместимость предприятия.");
            siteSize[site.Id] = count;
        }

        var policies = new HashSet<Guid>();
        if (state.Vacancies == null || state.Vacancies.Count != seats.Count ||
            state.Vacancies.Any(v => v == null || !seats.ContainsKey(v.StaffPositionId) ||
                !policies.Add(v.StaffPositionId) || v.AutoFill && !v.IsOpen))
            throw Invalid("Неверная вакансия или отсутствует политика найма.");

        var occupied = new HashSet<Guid>();
        var now = world.Clock.Now;
        foreach (var person in world.City.Residents)
        {
            if (person.Employment is not { } employment) continue;
            if (employment.StaffPositionId is not Guid seatId)
            {
                if (managed.Contains(employment.WorkplaceId) || employment.Source != EmploymentSource.Ordinary)
                    throw Invalid("На управляемой площадке у работника должно быть штатное место.");
                continue;
            }

            if (!seats.TryGetValue(seatId, out var seat) || sites[seat.SiteId].BuildingId != employment.WorkplaceId ||
                !occupied.Add(seatId) || !Enum.IsDefined(employment.Source) || employment.Source == EmploymentSource.Ordinary ||
                !ValidContractDates(employment, now) ||
                PersonnelService.Eligibility(person, now, buildings[employment.WorkplaceId].RequiredEducation,
                    jobs[seat.JobId].Requirements) != null)
                throw Invalid("Кадровое назначение не соответствует месту, квалификации или датам договора.");
        }

        if (state.History == null || state.History.Count > PersonnelService.HistoryLimit ||
            state.History.Any(e => e == null || e.Date < GameClock.Epoch || e.Date > now ||
                e.ResidentId == Guid.Empty || e.OrganizationId == Guid.Empty || !Enum.IsDefined(e.Action) ||
                !PersonnelService.ValidName(e.OrganizationName) || !PersonnelService.ValidName(e.SiteName) ||
                !PersonnelService.ValidName(e.JobName) || string.IsNullOrWhiteSpace(e.ResidentName) || e.ResidentName.Length > 200 ||
                string.IsNullOrWhiteSpace(e.Reason) || e.Reason.Length > 250 ||
                e.PreviousAssignment?.Length > 3 * PersonnelService.NameLimit + 6))
            throw Invalid("Неверная запись кадровой истории.");

        Dictionary<Guid, T> Index<T>(List<T>? list, Func<T, Guid> key, int limit = PersonnelService.StructureLimit) where T : class
        {
            if (list == null || list.Count > limit) throw Invalid("Превышен размер кадровых данных.");
            var result = new Dictionary<Guid, T>(list.Count);
            foreach (var entry in list)
            {
                if (entry == null || key(entry) == Guid.Empty || !ids.Add(key(entry)))
                    throw Invalid("Кадровые идентификаторы должны быть заполнены и уникальны.");
                result.Add(key(entry), entry);
            }
            return result;
        }
    }

    internal static bool ValidContractDates(EmploymentRecord employment, DateTime now) =>
        employment.HiredOn >= GameClock.Epoch && employment.HiredOn <= now &&
        (employment.LastAttendanceDate is not DateTime last || last >= employment.HiredOn.Date && last <= now);

    private static InvalidDataException Invalid(string message) => new("Кадровая политика. " + message);
}
