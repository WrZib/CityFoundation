using Library.PoliceService;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CityFoundation.ViewModels.PoliceService
{
    public sealed class PoliceFacilityCardViewModel : ModuleViewModel
    {
        private readonly PoliceFacilityService service = new();
        private readonly Action<Guid?> openPersonnel;
        private bool exists = true;

        private string facilityName = "";
        private string summary = "";
        private string typeLabel = "";
        private string cellLabel = "";
        private string hasRoadLabel = "";
        private string staffingLabel = "";
        private string inmatesLabel = "";
        private long incidentsResolved;
        private long suspectsDetained;
        private long inmatesReleased;

        private IReadOnlyList<PoliceUnitRow> units = Array.Empty<PoliceUnitRow>();
        private IReadOnlyList<PoliceIncidentRow> incidents = Array.Empty<PoliceIncidentRow>();
        private IReadOnlyList<PoliceInmateRow> inmates = Array.Empty<PoliceInmateRow>();
        private IReadOnlyList<PoliceHistoryRow> history = Array.Empty<PoliceHistoryRow>();
        private IReadOnlyList<ModuleOption> targetBuildings = Array.Empty<ModuleOption>();

        private PoliceVehicleType selectedVehicleType = PoliceVehicleType.PatrolCar;
        private Guid? selectedTargetBuildingId;
        private PoliceIncidentType selectedIncidentType = PoliceIncidentType.Disturbance;
        private PoliceIncidentSeverity selectedSeverity = PoliceIncidentSeverity.Medium;
        private Guid? selectedIncidentId;
        private Guid? selectedInmateId;

        public Guid BuildingId { get; }
        protected override bool ObjectExists => exists;

        public string FacilityName { get => facilityName; private set { if (facilityName != value) { facilityName = value; Notify(); } } }
        public string Summary { get => summary; private set { if (summary != value) { summary = value; Notify(); } } }
        public string TypeLabel { get => typeLabel; private set { if (typeLabel != value) { typeLabel = value; Notify(); } } }
        public string CellLabel { get => cellLabel; private set { if (cellLabel != value) { cellLabel = value; Notify(); } } }
        public string HasRoadLabel { get => hasRoadLabel; private set { if (hasRoadLabel != value) { hasRoadLabel = value; Notify(); } } }
        public string StaffingLabel { get => staffingLabel; private set { if (staffingLabel != value) { staffingLabel = value; Notify(); } } }
        public string InmatesLabel { get => inmatesLabel; private set { if (inmatesLabel != value) { inmatesLabel = value; Notify(); } } }
        public long IncidentsResolved { get => incidentsResolved; private set { if (incidentsResolved != value) { incidentsResolved = value; Notify(); } } }
        public long SuspectsDetained { get => suspectsDetained; private set { if (suspectsDetained != value) { suspectsDetained = value; Notify(); } } }
        public long InmatesReleased { get => inmatesReleased; private set { if (inmatesReleased != value) { inmatesReleased = value; Notify(); } } }

        public IReadOnlyList<PoliceUnitRow> Units => units;
        public IReadOnlyList<PoliceIncidentRow> Incidents => incidents;
        public IReadOnlyList<PoliceInmateRow> Inmates => inmates;
        public IReadOnlyList<PoliceHistoryRow> History => history;
        public IReadOnlyList<ModuleOption> TargetBuildings => targetBuildings;

        public IReadOnlyList<PoliceOption<PoliceVehicleType>> VehicleTypes { get; } =
            PoliceCatalog.VehicleSpecs.Select(v => new PoliceOption<PoliceVehicleType>(v.Type, v.Name)).ToArray();

        public IReadOnlyList<PoliceOption<PoliceIncidentType>> IncidentTypes { get; } =
            Enum.GetValues<PoliceIncidentType>().Select(t => new PoliceOption<PoliceIncidentType>(t, PoliceCatalog.IncidentLabel(t))).ToArray();

        public IReadOnlyList<PoliceOption<PoliceIncidentSeverity>> Severities { get; } =
            Enum.GetValues<PoliceIncidentSeverity>().Select(s => new PoliceOption<PoliceIncidentSeverity>(s, PoliceCatalog.SeverityLabel(s))).ToArray();

        public PoliceVehicleType SelectedVehicleType
        {
            get => selectedVehicleType;
            set { if (selectedVehicleType != value) { selectedVehicleType = value; Notify(); } }
        }

        public Guid? SelectedTargetBuildingId
        {
            get => selectedTargetBuildingId;
            set { if (selectedTargetBuildingId != value) { selectedTargetBuildingId = value; Notify(); RefreshCommands(); } }
        }

        public PoliceIncidentType SelectedIncidentType
        {
            get => selectedIncidentType;
            set { if (selectedIncidentType != value) { selectedIncidentType = value; Notify(); } }
        }

        public PoliceIncidentSeverity SelectedSeverity
        {
            get => selectedSeverity;
            set { if (selectedSeverity != value) { selectedSeverity = value; Notify(); } }
        }

        public Guid? SelectedIncidentId
        {
            get => selectedIncidentId;
            set { if (selectedIncidentId != value) { selectedIncidentId = value; Notify(); RefreshCommands(); } }
        }

        public Guid? SelectedInmateId
        {
            get => selectedInmateId;
            set { if (selectedInmateId != value) { selectedInmateId = value; Notify(); RefreshCommands(); } }
        }

        public bool AutoGenerateIncidents
        {
            get => CanRead && Context.City.Police.AutoGenerateIncidents;
            set
            {
                if (!CanRead || Context.City.Police.AutoGenerateIncidents == value) return;
                Run("Автогенерация происшествий", () => Context.City.Police.AutoGenerateIncidents = value);
                Notify();
            }
        }

        public RelayCommand PersonnelCommand { get; }
        public RelayCommand AddVehicleCommand { get; }
        public RelayCommand ReportIncidentCommand { get; }
        public RelayCommand DispatchCommand { get; }
        public RelayCommand ReleaseInmateCommand { get; }

        public PoliceFacilityCardViewModel(MainViewModel city, Guid buildingId, Action<Guid?> openPersonnel)
            : base(city)
        {
            BuildingId = buildingId;
            this.openPersonnel = openPersonnel;

            PersonnelCommand = new RelayCommand(OpenPersonnel, () => IsEditable);
            AddVehicleCommand = new RelayCommand(
                () => Run("Добавление транспорта", () => service.AddVehicle(Context, BuildingId, SelectedVehicleType)),
                () => IsEditable);
            ReportIncidentCommand = new RelayCommand(
                () => Run("Вызов полиции", () =>
                {
                    if (!SelectedTargetBuildingId.HasValue) throw new InvalidOperationException("Выберите здание для вызова.");
                    service.ReportIncident(Context, SelectedTargetBuildingId.Value, SelectedIncidentType, SelectedSeverity);
                }, refreshResidents: true),
                () => IsEditable && SelectedTargetBuildingId.HasValue,
                () => City.ReportFailure("Вызов полиции", "Выберите здание в списке (постройте хотя бы один дом или предприятие)."));
            DispatchCommand = new RelayCommand(
                () => Run("Отправка нарядов", () =>
                {
                    if (!SelectedIncidentId.HasValue) throw new InvalidOperationException("Выберите активное происшествие в таблице.");
                    int sent = service.DispatchUnits(Context, SelectedIncidentId.Value);
                    if (sent == 0) throw new InvalidOperationException("Дополнительные наряды не требуются, либо нет свободных машин / маршрута.");
                }, refreshResidents: true),
                () => IsEditable && SelectedIncidentId.HasValue,
                () => City.ReportFailure("Отправка нарядов", "Выберите активное происшествие в таблице."));
            ReleaseInmateCommand = new RelayCommand(
                () => Run("Освобождение", () =>
                {
                    if (!SelectedInmateId.HasValue) throw new InvalidOperationException("Выберите задержанного в списке.");
                    service.ReleaseInmate(Context, SelectedInmateId.Value);
                }),
                () => IsEditable && SelectedInmateId.HasValue,
                () => City.ReportFailure("Освобождение", "Выберите содержащегося в списке УИС/КПЗ."));

            Refresh(true);
        }

        protected override void ReadSnapshot(bool force)
        {
            var facility = PoliceFacilityService.Find(Context, BuildingId);
            var building = Context.City.Buildings.FirstOrDefault(b => b.Id == BuildingId);
            exists = facility != null && building != null;
            if (!exists)
            {
                FacilityName = "Подразделение снесено";
                Summary = "Здание удалено с карты.";
                return;
            }

            var info = PoliceFacilityService.Describe(Context, BuildingId).First();
            FacilityName = info.Name;
            TypeLabel = info.TypeLabel;
            CellLabel = info.CellLabel;
            HasRoadLabel = info.HasRoad ? "подключена" : "нет дороги";
            StaffingLabel = info.StaffingLabel;
            InmatesLabel = info.InmatesLabel;
            Summary = $"{info.TypeLabel} · Техника: {info.VehiclesLabel} · Штат: {info.StaffingLabel} · Места УИС/КПЗ: {info.InmatesLabel}";

            IncidentsResolved = facility!.Stats.IncidentsResolved;
            SuspectsDetained = facility.Stats.SuspectsDetained;
            InmatesReleased = facility.Stats.InmatesReleased;

            var incidentsById = Context.City.Police.Incidents.ToDictionary(i => i.Id);
            var unitRows = Context.City.Police.Units
                .Where(u => u.FacilityBuildingId == BuildingId)
                .Select(u => new PoliceUnitRow(
                    u.Id,
                    PoliceCatalog.Vehicle(u.VehicleType).Name,
                    UnitStatusLabel(u.Status),
                    u.CurrentIncidentId is Guid incId && incidentsById.TryGetValue(incId, out var inc)
                        ? $"{PoliceCatalog.IncidentLabel(inc.Type)} ({inc.TargetBuildingName})"
                        : "На базе"))
                .ToArray();
            SetRows(ref units, unitRows, nameof(Units));

            var incidentRows = Context.City.Police.Incidents
                .OrderBy(i => i.IsTerminal)
                .ThenByDescending(i => i.CreatedAt)
                .Take(30)
                .Select(i => new PoliceIncidentRow(
                    i.Id,
                    i.TargetBuildingName,
                    PoliceCatalog.IncidentLabel(i.Type),
                    PoliceCatalog.SeverityLabel(i.Severity),
                    IncidentStatusLabel(i.Status),
                    $"{i.ProgressPercent:F0}%",
                    i.AssignedUnitIds.Count))
                .ToArray();
            SetRows(ref incidents, incidentRows, nameof(Incidents));

            var inmateRows = Context.City.Police.Inmates
                .Where(i => i.FacilityBuildingId == BuildingId)
                .OrderBy(i => i.IsReleased)
                .ThenBy(i => i.ReleaseAt)
                .Take(50)
                .Select(i => new PoliceInmateRow(
                    i.Id,
                    i.Offense,
                    i.AdmittedAt.ToString("dd.MM HH:mm"),
                    i.ReleaseAt.ToString("dd.MM HH:mm"),
                    i.IsReleased ? "Освобождён" : "Под стражей"))
                .ToArray();
            SetRows(ref inmates, inmateRows, nameof(Inmates));

            var policeIds = Context.City.Police.Facilities.Select(f => f.BuildingId).ToHashSet();
            var targets = Context.City.Buildings
                .Where(b => !policeIds.Contains(b.Id))
                .Select(b => new ModuleOption(b.Id, $"{b.Name} ({b.Cell.X},{b.Cell.Y})"))
                .ToArray();
            SetRows(ref targetBuildings, targets, nameof(TargetBuildings));
            if (!SelectedTargetBuildingId.HasValue || !targets.Any(t => t.Id == SelectedTargetBuildingId))
                SelectedTargetBuildingId = targets.FirstOrDefault()?.Id;

            var historyRows = facility.History
                .AsEnumerable()
                .Reverse()
                .Select(h => new PoliceHistoryRow(h.Date.ToString("dd.MM HH:mm"), h.Message))
                .ToArray();
            SetRows(ref history, historyRows, nameof(History));
            Notify(nameof(AutoGenerateIncidents));
        }

        protected override void RefreshCommands()
        {
            PersonnelCommand.RaiseCanExecuteChanged();
            AddVehicleCommand.RaiseCanExecuteChanged();
            ReportIncidentCommand.RaiseCanExecuteChanged();
            DispatchCommand.RaiseCanExecuteChanged();
            ReleaseInmateCommand.RaiseCanExecuteChanged();
        }

        private void OpenPersonnel()
        {
            var orgId = Context.City.Personnel.Sites.FirstOrDefault(s => s.BuildingId == BuildingId)?.OrganizationId;
            openPersonnel(orgId);
        }

        private static string UnitStatusLabel(PoliceUnitStatus status) => status switch
        {
            PoliceUnitStatus.Idle => "На дежурстве",
            PoliceUnitStatus.EnRoute => "В пути на вызов",
            PoliceUnitStatus.OnScene => "На месте происшествия",
            PoliceUnitStatus.Returning => "Возвращается на базу",
            _ => "—"
        };

        private static string IncidentStatusLabel(PoliceIncidentStatus status) => status switch
        {
            PoliceIncidentStatus.Reported => "Ожидает наряд",
            PoliceIncidentStatus.Dispatched => "Наряд в пути",
            PoliceIncidentStatus.InProgress => "Пресечение",
            PoliceIncidentStatus.Resolved => "Пресечено",
            PoliceIncidentStatus.Cancelled => "Отменено",
            _ => "—"
        };
    }

    public sealed record PoliceUnitRow(Guid Id, string VehicleName, string StatusLabel, string Assignment);
    public sealed record PoliceIncidentRow(Guid Id, string BuildingName, string TypeLabel, string SeverityLabel, string StatusLabel, string Progress, int UnitsCount);
    public sealed record PoliceInmateRow(Guid Id, string Offense, string AdmittedAt, string ReleaseAt, string StatusLabel);
    public sealed record PoliceHistoryRow(string Date, string Message);
    public sealed record PoliceOption<T>(T Value, string Label);
}
