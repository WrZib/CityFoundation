using Library.Personnel;
using Library.Population;

namespace CityFoundation.ViewModels.Personnel;

public sealed class PersonnelViewModel : ModuleViewModel
{
    private readonly PersonnelService service = new();
    private (long Personnel, long City, long Roads, long Hour, Guid? Organization)? last;
    private long lastStructure = -1;
    private Guid? organizationId, seatId, candidateId;
    private bool reading;
    private StructureNode? selectedNode;
    private IReadOnlyList<StructureNode> tree = [];
    private IReadOnlyList<ModuleOption> organizations = [], associations = [], workplaces = [], sites = [], divisions = [], jobs = [];
    private IReadOnlyList<SeatItem> seats = [];
    private IReadOnlyList<CandidateItem> candidates = [];
    private IReadOnlyList<EmployeeItem> employees = [];
    private IReadOnlyList<DivisionItem> departments = [];
    private IReadOnlyList<DecisionItem> decisions = [];

    public IReadOnlyList<StructureNode> Tree => tree;
    public IReadOnlyList<ModuleOption> Organizations => organizations;
    public IReadOnlyList<ModuleOption> Associations => associations;
    public IReadOnlyList<ModuleOption> Workplaces => workplaces;
    public IReadOnlyList<ModuleOption> Sites => sites;
    public IReadOnlyList<ModuleOption> Divisions => divisions;
    public IReadOnlyList<ModuleOption> Jobs => jobs;
    public IReadOnlyList<SeatItem> Seats => seats;
    public IReadOnlyList<CandidateItem> Candidates => candidates;
    public IReadOnlyList<EmployeeItem> Employees => employees;
    public IReadOnlyList<DivisionItem> Departments => departments;
    public IReadOnlyList<DecisionItem> Decisions => decisions;
    public IReadOnlyList<RoleOption> Roles { get; } = Enum.GetValues<JobRole>().Select(r => new RoleOption(r, RoleName(r))).ToArray();
    public IReadOnlyList<EducationOption> Educations { get; } = Enum.GetValues<EducationLevel>()
        .Select(e => new EducationOption(e, ResidentRow.EducationTitle(e))).ToArray();

    public RelayCommand StructureCommand { get; }
    public RelayCommand StaffCommand { get; }

    public string Summary { get; private set; } = "Создайте организацию во вкладке «Структура».";
    public string CandidateHint { get; private set; } = "Выберите свободное открытое место.";
    public double Coverage { get; private set; }
    public string NameText { get; set; } = "";
    public Guid? AssociationId { get; set; }
    public Guid? WorkplaceId { get; set; }
    public Guid? StaffSiteId { get; set; }
    public Guid? StaffDivisionId { get; set; }
    public Guid? StaffJobId { get; set; }
    public JobRole Role { get; set; }
    public EducationLevel Education { get; set; }
    public bool EligibleOnly { get => eligibleOnly; set { eligibleOnly = value; ReadCandidates(); } }
    private bool eligibleOnly = true;

    public Guid? OrganizationId
    {
        get => organizationId;
        set
        {
            if (organizationId == value) return;
            organizationId = value;
            if (!reading) Refresh(true);
        }
    }

    public Guid? SeatId
    {
        get => seatId;
        set
        {
            if (seatId == value) return;
            seatId = value;
            if (!reading) { ReadCandidates(); RefreshCommands(); }
        }
    }

    public Guid? CandidateId
    {
        get => candidateId;
        set { candidateId = value; if (!reading) StaffCommand.RaiseCanExecuteChanged(); }
    }

    public PersonnelViewModel(MainViewModel city, Guid? focus = null) : base(city)
    {
        organizationId = focus;
        StructureCommand = new(ExecuteStructure, CanEditStructure);
        StaffCommand = new(ExecuteStaff, CanEditStaff);
        Refresh(true);
    }

    public void FocusOrganization(Guid id)
    {
        OrganizationId = id;
        Notify(nameof(OrganizationId));
    }

    public void SelectNode(StructureNode? node)
    {
        selectedNode = node;
        if (node == null || reading || !CanRead) return;
        if (node.OrganizationId is Guid org) FocusOrganization(org);
        NameText = node.Name;
        if (node.Kind is StructureKind.Association or StructureKind.Organization) AssociationId = node.AssociationId;
        if (node.Job is { } job) { Role = job.Role; Education = job.Requirements.MinimumEducation; }
        Notify(nameof(NameText));
        Notify(nameof(AssociationId));
        Notify(nameof(Role));
        Notify(nameof(Education));
        StructureCommand.RaiseCanExecuteChanged();
    }

    protected override void ReadSnapshot(bool force)
    {
        var state = Context.City.Personnel;
        var stamp = (Personnel: state.Revision, City: Context.City.Revision, Roads: Context.RoadNetwork.Revision,
            Hour: Context.Clock.ElapsedTicks / TimeSpan.TicksPerHour, Organization: organizationId);
        if (!force && last == stamp) return;

        reading = true;
        try
        {
            var org = organizationId;
            var selectedSeat = seatId;
            var association = AssociationId;
            var workplace = WorkplaceId;
            var site = StaffSiteId;
            var division = StaffDivisionId;
            var job = StaffJobId;

            SetRows(ref organizations, state.Organizations.Select(o => new ModuleOption(o.Id, o.Name)).ToArray(), nameof(Organizations));
            SetRows(ref associations, state.Associations.Select(a => new ModuleOption(a.Id, a.Name))
                .Prepend(new ModuleOption(null, "Без объединения")).ToArray(), nameof(Associations));
            var attached = state.Sites.Select(s => s.BuildingId).ToHashSet();
            SetRows(ref workplaces, Context.City.Buildings.Where(b => b.Kind == BuildingKind.Workplace && !attached.Contains(b.Id))
                .Select(b => new ModuleOption(b.Id, $"{b.Name} · {b.Cell.X},{b.Cell.Y}")).ToArray(), nameof(Workplaces));
            organizationId = organizations.Any(o => o.Id == org) ? org : organizations.FirstOrDefault()?.Id;

            if (lastStructure != state.StructureRevision)
            {
                tree = BuildTree(state);
                lastStructure = state.StructureRevision;
                Notify(nameof(Tree));
            }

            var orgDepartments = state.Departments.Where(d => d.OrganizationId == organizationId).ToDictionary(d => d.Id);
            SetRows(ref sites, state.Sites.Where(s => s.OrganizationId == organizationId)
                .Select(s => new ModuleOption(s.Id, s.Name)).ToArray(), nameof(Sites));
            SetRows(ref divisions, state.Divisions.Where(d => orgDepartments.ContainsKey(d.DepartmentId))
                .Select(d => new ModuleOption(d.Id, $"{orgDepartments[d.DepartmentId].Name} / {d.Name}")).ToArray(), nameof(Divisions));
            SetRows(ref jobs, state.Jobs.Where(j => j.OrganizationId == organizationId)
                .Select(j => new ModuleOption(j.Id, j.Name)).ToArray(), nameof(Jobs));

            var summary = organizationId is Guid id ? service.Describe(Context, id) : new StaffingSummary(0, 0, 0, []);
            Coverage = summary.StaffingPercent;
            Summary = organizationId.HasValue
                ? $"Площадок {summary.Sites} · департаментов {summary.Departments} · отделов {summary.Divisions}\n" +
                  $"Штат {summary.Seats.Count} · занято {summary.Occupied} · свободно {summary.Free} · открыто {summary.Open} · укомплектованность {Coverage:F0}%"
                : "Создайте организацию во вкладке «Структура».";
            SetRows(ref seats, summary.Seats.Select(s => new SeatItem(s.Position.Id, s.Site.Name, s.Division.Name,
                s.Job.Name, ResidentRow.EducationTitle(s.Job.Requirements.MinimumEducation), s.Worker?.Id, s.Worker?.Name ?? "—",
                s.Worker != null ? "Занято" : s.Vacancy.IsOpen ? "Открыто" : "Закрыто", s.Vacancy.AutoFill)).ToArray(), nameof(Seats));
            SetRows(ref employees, summary.Seats.Where(s => s.Worker != null).Select(s => new EmployeeItem(s.Worker!.Name,
                s.Site.Name, s.Division.Name, s.Job.Name, ResidentRow.EducationTitle(s.Worker.Education.Level),
                s.Worker.Employment!.DaysWorked, s.Worker.Employment.HiredOn.ToString("dd.MM.yyyy"))).ToArray(), nameof(Employees));
            SetRows(ref departments, summary.Seats.GroupBy(s => s.Division.Id)
                .Select(g => new DivisionItem(g.First().Division.Name, g.Count(), g.Count(s => s.Worker != null))).ToArray(), nameof(Departments));
            SetRows(ref decisions, state.History.AsEnumerable().Reverse().Select(e => new DecisionItem(e.Date.ToString("dd.MM HH:mm"),
                e.ResidentName, e.OrganizationName, e.SiteName, e.JobName, e.Reason, e.PreviousAssignment ?? "—")).ToArray(), nameof(Decisions));

            AssociationId = associations.Any(a => a.Id == association) ? association : null;
            WorkplaceId = Restore(workplaces, workplace);
            StaffSiteId = Restore(sites, site);
            StaffDivisionId = Restore(divisions, division);
            StaffJobId = Restore(jobs, job);
            seatId = seats.Any(s => s.Id == selectedSeat) ? selectedSeat : null;
            Notify(nameof(Summary));
            Notify(nameof(Coverage));
            Notify(nameof(OrganizationId));
            Notify(nameof(AssociationId));
            Notify(nameof(WorkplaceId));
            Notify(nameof(StaffSiteId));
            Notify(nameof(StaffDivisionId));
            Notify(nameof(StaffJobId));
            Notify(nameof(SeatId));
            last = (stamp.Personnel, stamp.City, stamp.Roads, stamp.Hour, organizationId);
            ReadCandidates();
        }
        finally { reading = false; }
    }

    private void ReadCandidates()
    {
        if (!CanRead) return;
        var selected = candidateId;
        var seat = seats.FirstOrDefault(s => s.Id == seatId);
        var rows = seat != null && seat.State == "Открыто"
            ? service.AssessCandidates(Context, seat.Id).Where(c => !EligibleOnly || c.Problem == null)
                .Select(c => new CandidateItem(c.ResidentId, c.Name, c.Age, ResidentRow.EducationTitle(c.Education),
                    c.WorkplaceId.HasValue ? "Перевод" : "Назначение", c.WorkplaceId.HasValue, c.Problem)).ToArray()
            : Array.Empty<CandidateItem>();
        SetRows(ref candidates, rows, nameof(Candidates));
        CandidateHint = seat?.State != "Открыто" ? "Выберите свободное открытое место." :
            rows.Length == 0 ? "Подходящих кандидатов нет." : "";
        Notify(nameof(CandidateHint));
        candidateId = rows.Any(c => c.Id == selected) ? selected : null;
        Notify(nameof(CandidateId));
        StaffCommand.RaiseCanExecuteChanged();
    }

    private bool CanEditStructure(object? operation) => IsEditable && ((operation as string) switch
    {
        "Association" or "Organization" => true,
        "Department" or "Job" or "Attach" => organizationId.HasValue,
        "Division" => selectedNode?.Kind == StructureKind.Department,
        "Save" or "Delete" => selectedNode != null,
        _ => false
    });

    private void ExecuteStructure(object? operation)
    {
        Guid? created = null;
        string title = (operation as string) switch
        {
            "Association" => "Создание объединения", "Organization" => "Создание организации",
            "Department" => "Создание департамента", "Division" => "Создание отдела", "Job" => "Создание должности",
            "Attach" => "Подключение предприятия", "Save" => "Изменение структуры", _ => "Удаление элемента"
        };
        var selected = selectedNode;
        Run(title, () =>
        {
            switch (operation as string)
            {
                case "Association": service.CreateAssociation(Context, NameText); break;
                case "Organization": created = service.CreateOrganization(Context, NameText, AssociationId).Id; break;
                case "Department": service.CreateDepartment(Context, Required(organizationId, "организацию"), NameText); break;
                case "Division": service.CreateDivision(Context, Required(selected?.Id, "департамент"), NameText); break;
                case "Job": service.CreateJob(Context, Required(organizationId, "организацию"), NameText, Role, Education); break;
                case "Attach": service.AttachSite(Context, Required(organizationId, "организацию"), Required(WorkplaceId, "предприятие")); break;
                case "Save": service.EditStructure(Context, selected!.Kind, selected.Id, NameText, AssociationId, Role, Education); break;
                case "Delete": service.DeleteStructure(Context, selected!.Kind, selected.Id); break;
            }
        }, refreshResidents: true);
        if (created is Guid id) FocusOrganization(id);
    }

    private bool CanEditStaff(object? operation)
    {
        if (!IsEditable) return false;
        var seat = seats.FirstOrDefault(s => s.Id == seatId);
        var candidate = candidates.FirstOrDefault(c => c.Id == candidateId);
        return (operation as string) switch
        {
            "Create" => sites.Count > 0 && divisions.Count > 0 && jobs.Count > 0,
            "Open" or "Auto" or "Close" => seat != null,
            "Delete" => seat is { WorkerId: null },
            "Hire" => candidate is { Employed: false, Problem: null },
            "Transfer" => candidate is { Employed: true, Problem: null },
            "Dismiss" => seat?.WorkerId.HasValue == true,
            _ => false
        };
    }

    private void ExecuteStaff(object? operation)
    {
        var seat = seats.FirstOrDefault(s => s.Id == seatId);
        string title = (operation as string) switch
        {
            "Create" => "Добавление штатного места", "Open" => "Открытие вакансии", "Auto" => "Настройка автоподбора",
            "Close" => "Закрытие вакансии", "Delete" => "Удаление штатного места", "Hire" => "Назначение работника",
            "Transfer" => "Перевод работника", _ => "Увольнение работника"
        };
        Run(title, () =>
        {
            switch (operation as string)
            {
                case "Create": service.CreatePosition(Context, Required(StaffSiteId, "площадку"), Required(StaffDivisionId, "отдел"),
                    Required(StaffJobId, "должность")); break;
                case "Open": service.SetVacancy(Context, seat!.Id, true, false); break;
                case "Auto": service.SetVacancy(Context, seat!.Id, true, !seat.AutoFill); break;
                case "Close": service.SetVacancy(Context, seat!.Id, false, false); break;
                case "Delete": service.DeleteStructure(Context, StructureKind.Seat, seat!.Id); break;
                case "Hire": service.Hire(Context, Required(candidateId, "кандидата"), seat!.Id); break;
                case "Transfer": service.Transfer(Context, Required(candidateId, "кандидата"), seat!.Id); break;
                case "Dismiss": service.Dismiss(Context, seat!.WorkerId!.Value); break;
            }
        }, refreshResidents: true);
    }

    protected override void RefreshCommands()
    {
        StructureCommand.RaiseCanExecuteChanged();
        StaffCommand.RaiseCanExecuteChanged();
    }

    private static Guid Required(Guid? id, string name) => id ?? throw new InvalidOperationException($"Выберите {name}.");
    private static Guid? Restore(IReadOnlyList<ModuleOption> rows, Guid? id) =>
        rows.Any(r => r.Id == id) ? id : rows.FirstOrDefault()?.Id;

    private static IReadOnlyList<StructureNode> BuildTree(PersonnelState state)
    {
        var orgs = state.Organizations.ToLookup(o => o.AssociationId);
        var sites = state.Sites.ToLookup(s => s.OrganizationId);
        var departments = state.Departments.ToLookup(d => d.OrganizationId);
        var divisions = state.Divisions.ToLookup(d => d.DepartmentId);
        var jobs = state.Jobs.ToLookup(j => j.OrganizationId);

        return state.Associations.Select(a => new StructureNode(a.Id, StructureKind.Association, a.Name, "Объединение", null, a.Id,
            orgs[a.Id].Select(Node).ToArray())).Concat(orgs[null].Select(Node)).ToArray();

        StructureNode Node(Organization o) => new(o.Id, StructureKind.Organization, o.Name, "Организация", o.Id, o.AssociationId,
            sites[o.Id].Select(s => new StructureNode(s.Id, StructureKind.Site, s.Name, "Площадка", o.Id, null, []))
                .Concat(departments[o.Id].Select(d => new StructureNode(d.Id, StructureKind.Department, d.Name, "Департамент", o.Id, null,
                    divisions[d.Id].Select(u => new StructureNode(u.Id, StructureKind.Division, u.Name, "Отдел", o.Id, null, [])).ToArray())))
                .Concat(jobs[o.Id].Select(j => new StructureNode(j.Id, StructureKind.Job, j.Name, "Должность", o.Id, null, [], j))).ToArray());
    }

    public static string RoleName(JobRole role) => role switch
    {
        JobRole.Director => "Директор", JobRole.WorkshopLead => "Руководитель цеха", JobRole.Technologist => "Технолог",
        JobRole.Spinner => "Оператор прядильного станка", JobRole.Weaver => "Ткач", JobRole.Seamster => "Швея",
        JobRole.Storekeeper => "Кладовщик", JobRole.Doctor => "Врач", JobRole.Paramedic => "Фельдшер", _ => "Общая роль"
    };
}

public sealed record StructureNode(Guid Id, StructureKind Kind, string Name, string Label, Guid? OrganizationId,
    Guid? AssociationId, IReadOnlyList<StructureNode> Children, JobPosition? Job = null)
{
    public string Title => $"{Label} · {Name}";
}
public sealed record RoleOption(JobRole Role, string Label);
public sealed record EducationOption(EducationLevel Education, string Label);
public sealed record SeatItem(Guid Id, string Site, string Division, string Job, string Education, Guid? WorkerId, string Worker,
    string State, bool AutoFill);
public sealed record EmployeeItem(string Name, string Site, string Division, string Job, string Education, int DaysWorked, string HiredOn);
public sealed record CandidateItem(Guid Id, string Name, int Age, string Education, string Action, bool Employed, string? Problem);
public sealed record DivisionItem(string Name, int Seats, int Workers);
public sealed record DecisionItem(string Date, string Resident, string Organization, string Site, string Position, string Reason, string Previous);
