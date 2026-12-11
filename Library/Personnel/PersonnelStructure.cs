using Library.Models;
using Library.Population;

namespace Library.Personnel;

public enum StructureKind { Association, Organization, Site, Department, Division, Job, Seat }

public sealed partial class PersonnelService
{
    internal const int StructureLimit = 2_000;
    internal const int SeatLimit = 10_000;
    internal const int HistoryLimit = 400;
    internal const int NameLimit = 100;

    public ProductionAssociation CreateAssociation(World world, string name)
    {
        var state = world.City.Personnel;
        EnsureRoom(state.Associations.Count, 1);
        var title = CleanName(name);
        var association = new ProductionAssociation(world.City.NewId(), title);
        state.Associations.Add(association);
        state.Touch(true);
        return association;
    }

    public Organization CreateOrganization(World world, string name, Guid? associationId = null)
    {
        var state = world.City.Personnel;
        EnsureRoom(state.Organizations.Count, 1);
        EnsureAssociation(state, associationId);
        var title = CleanName(name);
        var organization = new Organization(world.City.NewId(), title, associationId);
        state.Organizations.Add(organization);
        state.Touch(true);
        return organization;
    }

    public Department CreateDepartment(World world, Guid organizationId, string name)
    {
        var state = world.City.Personnel;
        Require(state.Organizations, o => o.Id == organizationId, "Организация");
        EnsureRoom(state.Departments.Count, 1);
        var title = CleanName(name);
        var department = new Department(world.City.NewId(), organizationId, title);
        state.Departments.Add(department);
        state.Touch(true);
        return department;
    }

    public Division CreateDivision(World world, Guid departmentId, string name)
    {
        var state = world.City.Personnel;
        Require(state.Departments, d => d.Id == departmentId, "Департамент");
        EnsureRoom(state.Divisions.Count, 1);
        var title = CleanName(name);
        var division = new Division(world.City.NewId(), departmentId, title);
        state.Divisions.Add(division);
        state.Touch(true);
        return division;
    }

    public JobPosition CreateJob(World world, Guid organizationId, string name, JobRole role, EducationLevel education)
    {
        var state = world.City.Personnel;
        Require(state.Organizations, o => o.Id == organizationId, "Организация");
        EnsureRoom(state.Jobs.Count, 1);
        CheckJob(role, education);
        var title = CleanName(name);
        var job = new JobPosition(world.City.NewId(), organizationId, title, role, new(education));
        state.Jobs.Add(job);
        state.Touch(true);
        return job;
    }

    /// <summary>Adopts existing contracts as a unit, preserving their start and attendance records.</summary>
    public OrganizationSite AttachSite(World world, Guid organizationId, Guid buildingId)
    {
        var state = world.City.Personnel;
        var organization = Require(state.Organizations, o => o.Id == organizationId, "Организация");
        var building = Require(world.City.Buildings, b => b.Id == buildingId && (b.Kind == BuildingKind.Workplace || b.Kind == BuildingKind.MedicalClinic || b.Kind == BuildingKind.MedicalHospital), "Предприятие");
        if (state.Sites.Any(s => s.BuildingId == buildingId))
            throw new InvalidOperationException("Предприятие уже подключено к кадровому управлению.");

        var workers = world.City.Residents.Where(r => r.Employment?.WorkplaceId == buildingId).OrderBy(r => r.Id).ToArray();
        if (workers.Length > building.Capacity || workers.Any(r => r.Employment!.StaffPositionId.HasValue ||
                !PersonnelValidation.ValidContractDates(r.Employment, world.Clock.Now) ||
                Eligibility(r, world.Clock.Now, building.RequiredEducation) != null))
            throw new InvalidOperationException("Действующих работников нельзя распределить без изменения их договоров.");
        EnsureRoom(state.Sites.Count, 1);
        if (workers.Length > 0) EnsureStaffRoom(state, 1, 1, 1, workers.Length);

        var site = new OrganizationSite(world.City.NewId(), organization.Id, building.Id, SiteName(building));
        state.Sites.Add(site);
        if (workers.Length > 0)
        {
            var department = new Department(world.City.NewId(), organization.Id, "Действующий персонал");
            var division = new Division(world.City.NewId(), department.Id, "Работники предприятия");
            var job = new JobPosition(world.City.NewId(), organization.Id, "Действующая должность", JobRole.General,
                new(building.RequiredEducation));
            state.Departments.Add(department);
            state.Divisions.Add(division);
            state.Jobs.Add(job);
            foreach (var worker in workers)
            {
                var seat = AddSeat(world, site.Id, division.Id, job.Id, false, false);
                worker.Employment!.StaffPositionId = seat.Id;
                worker.Employment.Source = EmploymentSource.Existing;
                Record(world, worker, new(seat, site, organization, job, division), PersonnelAction.Adopted,
                    "Подключение действующего предприятия");
            }
        }
        state.Touch(true);
        return site;
    }

    public StaffPosition CreatePosition(World world, Guid siteId, Guid divisionId, Guid jobId)
    {
        var state = world.City.Personnel;
        var site = Require(state.Sites, s => s.Id == siteId, "Площадка");
        var workplace = Require(world.City.Buildings, b => b.Id == site.BuildingId, "Предприятие");
        var division = Require(state.Divisions, d => d.Id == divisionId, "Отдел");
        var department = Require(state.Departments, d => d.Id == division.DepartmentId, "Департамент");
        var job = Require(state.Jobs, j => j.Id == jobId, "Должность");
        if (site.OrganizationId != department.OrganizationId || site.OrganizationId != job.OrganizationId)
            throw new InvalidOperationException("Площадка, отдел и должность должны относиться к одной организации.");
        if (state.Positions.Count(p => p.SiteId == siteId) >= workplace.Capacity)
            throw new InvalidOperationException("Штатное расписание достигло вместимости здания.");
        EnsureRoom(state.Positions.Count, 1, SeatLimit);
        var seat = AddSeat(world, siteId, divisionId, jobId, false, false);
        state.Touch(true);
        return seat;
    }

    /// <summary>Updates a selected structure element and maintains qualifications for incumbents.</summary>
    public void EditStructure(World world, StructureKind kind, Guid id, string name, Guid? associationId = null,
        JobRole role = JobRole.General, EducationLevel education = EducationLevel.None)
    {
        var state = world.City.Personnel;
        var title = CleanName(name);
        switch (kind)
        {
            case StructureKind.Association:
                Replace(state.Associations, a => a.Id == id, a => a with { Name = title }, "Объединение");
                break;
            case StructureKind.Organization:
                EnsureAssociation(state, associationId);
                Replace(state.Organizations, o => o.Id == id, o => o with { Name = title, AssociationId = associationId }, "Организация");
                break;
            case StructureKind.Site:
                Replace(state.Sites, s => s.Id == id, s => s with { Name = title }, "Площадка");
                break;
            case StructureKind.Department:
                Replace(state.Departments, d => d.Id == id, d => d with { Name = title }, "Департамент");
                break;
            case StructureKind.Division:
                Replace(state.Divisions, d => d.Id == id, d => d with { Name = title }, "Отдел");
                break;
            case StructureKind.Job:
                CheckJob(role, education);
                var seats = state.Positions.Where(p => p.JobId == id).Select(p => p.Id).ToHashSet();
                if (world.City.Residents.Any(r => r.Employment?.StaffPositionId is Guid seat && seats.Contains(seat) &&
                    r.Education.Level < education))
                    throw new InvalidOperationException("Новые требования не выполняются действующими работниками. Сначала переведите их.");
                Replace(state.Jobs, j => j.Id == id, j => j with { Name = title, Role = role, Requirements = new(education) }, "Должность");
                break;
            default:
                throw new InvalidOperationException("Выберите редактируемый элемент структуры.");
        }
        state.Touch(true);
    }

    public void DeleteStructure(World world, StructureKind kind, Guid id)
    {
        var state = world.City.Personnel;
        switch (kind)
        {
            case StructureKind.Association:
                Remove(state.Associations, a => a.Id == id, state.Organizations.Any(o => o.AssociationId == id), "Объединение");
                break;
            case StructureKind.Organization:
                Remove(state.Organizations, o => o.Id == id, state.Sites.Any(s => s.OrganizationId == id) ||
                    state.Departments.Any(d => d.OrganizationId == id) || state.Jobs.Any(j => j.OrganizationId == id), "Организация");
                break;
            case StructureKind.Site:
                var site = Require(state.Sites, s => s.Id == id, "Площадка");
                if (world.City.Textile.Factories.Any(f => f.BuildingId == site.BuildingId))
                    throw new InvalidOperationException("Кадровая площадка нужна фабрике и удаляется при сносе здания.");
                Remove(state.Sites, s => s.Id == id, state.Positions.Any(p => p.SiteId == id), "Площадка");
                break;
            case StructureKind.Department:
                Remove(state.Departments, d => d.Id == id, state.Divisions.Any(d => d.DepartmentId == id), "Департамент");
                break;
            case StructureKind.Division:
                Remove(state.Divisions, d => d.Id == id, state.Positions.Any(p => p.DivisionId == id), "Отдел");
                break;
            case StructureKind.Job:
                Remove(state.Jobs, j => j.Id == id, state.Positions.Any(p => p.JobId == id), "Должность");
                break;
            case StructureKind.Seat:
                Remove(state.Positions, p => p.Id == id,
                    world.City.Residents.Any(r => r.Employment?.StaffPositionId == id), "Штатное место");
                state.Vacancies.RemoveAll(v => v.StaffPositionId == id);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
        state.Touch(true);
    }

    private static void Remove<T>(List<T> list, Predicate<T> matches, bool hasDependents, string kind)
    {
        if (hasDependents)
            throw new InvalidOperationException("Сначала освободите место или удалите зависимые элементы.");
        if (list.RemoveAll(matches) == 0) throw new InvalidOperationException($"{kind}: запись уже удалена.");
    }

    private static void Replace<T>(List<T> list, Predicate<T> matches, Func<T, T> update, string kind)
    {
        int index = list.FindIndex(matches);
        if (index < 0) throw new InvalidOperationException($"{kind}: запись уже удалена.");
        list[index] = update(list[index]);
    }

    private static void EnsureAssociation(PersonnelState state, Guid? associationId)
    {
        if (associationId.HasValue) Require(state.Associations, a => a.Id == associationId, "Объединение");
    }

    internal static string CleanName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameLimit)
            throw new ArgumentException($"Введите название длиной от 1 до {NameLimit} символов.");
        return name.Trim();
    }

    internal static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= NameLimit;

    private static void CheckJob(JobRole role, EducationLevel education)
    {
        if (!Enum.IsDefined(role) || !Enum.IsDefined(education))
            throw new ArgumentException("Выберите профессиональную роль и уровень образования.");
    }

    private static void EnsureStaffRoom(PersonnelState state, int departments, int divisions, int jobs, int seats)
    {
        EnsureRoom(state.Departments.Count, departments);
        EnsureRoom(state.Divisions.Count, divisions);
        EnsureRoom(state.Jobs.Count, jobs);
        EnsureRoom(state.Positions.Count, seats, SeatLimit);
    }

    internal static void CheckFactoryRoom(PersonnelState state)
    {
        const int initialSeats = 12;
        if (CityBuildingService.WorkplaceCapacity < initialSeats)
            throw new InvalidOperationException("В здании недостаточно места для типового штата фабрики.");
        EnsureRoom(state.Organizations.Count, 1);
        EnsureRoom(state.Sites.Count, 1);
        EnsureStaffRoom(state, 2, 4, 7, initialSeats);
    }

    internal void CreateFactoryStaff(World world, CityBuilding building)
    {
        var organization = CreateOrganization(world, building.Name);
        var site = AttachSite(world, organization.Id, building.Id);
        var administration = CreateDepartment(world, organization.Id, "Управление");
        var office = CreateDivision(world, administration.Id, "Администрация");
        var production = CreateDepartment(world, organization.Id, "Производство");
        AddJobAndSeats(office, "Директор", JobRole.Director, EducationLevel.Higher, 1);
        AddJobAndSeats(office, "Технолог", JobRole.Technologist, EducationLevel.Vocational, 1);
        AddJobAndSeats(office, "Кладовщик", JobRole.Storekeeper, EducationLevel.Secondary, 1);
        var lead = CreateJob(world, organization.Id, "Руководитель цеха", JobRole.WorkshopLead, EducationLevel.Vocational);
        foreach (var (divisionName, roleName, role) in new[]
        {
            ("Прядильный участок", "Оператор прядильного оборудования", JobRole.Spinner),
            ("Ткацкий участок", "Ткач", JobRole.Weaver),
            ("Швейный участок", "Швея", JobRole.Seamster)
        })
        {
            var division = CreateDivision(world, production.Id, divisionName);
            OpenSeat(division, lead);
            AddJobAndSeats(division, roleName, role, EducationLevel.Secondary, 2);
        }

        void AddJobAndSeats(Division division, string name, JobRole role, EducationLevel level, int count)
        {
            var job = CreateJob(world, organization.Id, name, role, level);
            for (int i = 0; i < count; i++) OpenSeat(division, job);
        }

        void OpenSeat(Division division, JobPosition job)
        {
            var seat = CreatePosition(world, site.Id, division.Id, job.Id);
            SetVacancy(world, seat.Id, true, false);
        }
    }

    internal static void CheckMedicalRoom(PersonnelState state, int departments, int divisions, int jobs, int seats)
    {
        if (CityBuildingService.WorkplaceCapacity < seats)
            throw new InvalidOperationException("В здании недостаточно места для штата учреждения.");
        EnsureRoom(state.Organizations.Count, 1);
        EnsureRoom(state.Sites.Count, 1);
        EnsureStaffRoom(state, departments, divisions, jobs, seats);
    }

    internal void CreateMedicalStaff(World world, CityBuilding building, IReadOnlyList<MedicalStaffSpec> staff)
    {
        var organization = CreateOrganization(world, building.Name);
        var site = AttachSite(world, organization.Id, building.Id);
        var department = CreateDepartment(world, organization.Id, "Медицинский персонал");

        foreach (var group in staff.GroupBy(s => s.DivisionName))
        {
            var division = CreateDivision(world, department.Id, group.Key);
            foreach (var spec in group)
            {
                var job = CreateJob(world, organization.Id, spec.JobName, spec.Role, spec.Education);
                for (int i = 0; i < spec.Count; i++)
                {
                    var seat = CreatePosition(world, site.Id, division.Id, job.Id);
                    SetVacancy(world, seat.Id, true, false);
                }
            }
        }
    }

    public sealed record MedicalStaffSpec(string DivisionName, string JobName, JobRole Role, EducationLevel Education, int Count);

    internal static void CheckServiceRoom(PersonnelState state, int departments, int divisions, int jobs, int seats)
    {
        if (CityBuildingService.WorkplaceCapacity < seats)
            throw new InvalidOperationException("В здании недостаточно места для штата службы.");
        EnsureRoom(state.Organizations.Count, 1);
        EnsureRoom(state.Sites.Count, 1);
        EnsureStaffRoom(state, departments, divisions, jobs, seats);
    }

    internal void CreateServiceStaff(World world, CityBuilding building, string departmentName, IReadOnlyList<ServiceStaffSpec> staff)
    {
        var organization = CreateOrganization(world, building.Name);
        var site = AttachSite(world, organization.Id, building.Id);
        var department = CreateDepartment(world, organization.Id, departmentName);

        foreach (var group in staff.GroupBy(s => s.DivisionName))
        {
            var division = CreateDivision(world, department.Id, group.Key);
            foreach (var spec in group)
            {
                var job = CreateJob(world, organization.Id, spec.JobName, spec.Role, spec.Education);
                for (int i = 0; i < spec.Count; i++)
                {
                    var seat = CreatePosition(world, site.Id, division.Id, job.Id);
                    SetVacancy(world, seat.Id, true, true);
                }
            }
        }
    }

    public sealed record ServiceStaffSpec(string DivisionName, string JobName, JobRole Role, EducationLevel Education, int Count);

    internal static void EnsureRoom(int count, int additional, int limit = StructureLimit)
    {
        if (count > limit - additional)
            throw new InvalidOperationException("Достигнут предел хранения для этого вида записей.");
    }

    private static string SiteName(CityBuilding building) => building.Name.Length > NameLimit
        ? building.Name[..NameLimit].TrimEnd() : building.Name;

    private static StaffPosition AddSeat(World world, Guid siteId, Guid divisionId, Guid jobId, bool open, bool autoFill)
    {
        var seat = new StaffPosition(world.City.NewId(), siteId, divisionId, jobId);
        world.City.Personnel.Positions.Add(seat);
        world.City.Personnel.Vacancies.Add(new(seat.Id, open, autoFill));
        return seat;
    }

    private static T Require<T>(IEnumerable<T> values, Func<T, bool> matches, string kind) where T : class =>
        values.FirstOrDefault(matches) ?? throw new InvalidOperationException($"{kind}: выберите существующую запись.");
}
