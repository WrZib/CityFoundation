using Library.FireService;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CityFoundation.ViewModels.FireService
{
    public sealed class FireStationCardViewModel : ModuleViewModel
    {
        private readonly FireStationService service = new();
        private readonly Action<Guid?> openPersonnel;
        private bool exists = true;

        private string stationName = "";
        private string summary = "";
        private string typeLabel = "";
        private string cellLabel = "";
        private string hasRoadLabel = "";
        private string staffingLabel = "";
        private long incidentsResolved;
        private long firesExtinguished;
        private long rescuesCompleted;

        private IReadOnlyList<FireCrewRow> crews = Array.Empty<FireCrewRow>();
        private IReadOnlyList<FireIncidentRow> incidents = Array.Empty<FireIncidentRow>();
        private IReadOnlyList<FireHistoryRow> history = Array.Empty<FireHistoryRow>();
        private IReadOnlyList<ModuleOption> targetBuildings = Array.Empty<ModuleOption>();

        private FireVehicleType selectedVehicleType = FireVehicleType.Tanker;
        private Guid? selectedTargetBuildingId;
        private FireIncidentType selectedIncidentType = FireIncidentType.ResidentialFire;
        private FireIncidentSeverity selectedSeverity = FireIncidentSeverity.Medium;
        private Guid? selectedIncidentId;

        public Guid BuildingId { get; }
        protected override bool ObjectExists => exists;

        public string StationName { get => stationName; private set { if (stationName != value) { stationName = value; Notify(); } } }
        public string Summary { get => summary; private set { if (summary != value) { summary = value; Notify(); } } }
        public string TypeLabel { get => typeLabel; private set { if (typeLabel != value) { typeLabel = value; Notify(); } } }
        public string CellLabel { get => cellLabel; private set { if (cellLabel != value) { cellLabel = value; Notify(); } } }
        public string HasRoadLabel { get => hasRoadLabel; private set { if (hasRoadLabel != value) { hasRoadLabel = value; Notify(); } } }
        public string StaffingLabel { get => staffingLabel; private set { if (staffingLabel != value) { staffingLabel = value; Notify(); } } }
        public long IncidentsResolved { get => incidentsResolved; private set { if (incidentsResolved != value) { incidentsResolved = value; Notify(); } } }
        public long FiresExtinguished { get => firesExtinguished; private set { if (firesExtinguished != value) { firesExtinguished = value; Notify(); } } }
        public long RescuesCompleted { get => rescuesCompleted; private set { if (rescuesCompleted != value) { rescuesCompleted = value; Notify(); } } }

        public IReadOnlyList<FireCrewRow> Crews => crews;
        public IReadOnlyList<FireIncidentRow> Incidents => incidents;
        public IReadOnlyList<FireHistoryRow> History => history;
        public IReadOnlyList<ModuleOption> TargetBuildings => targetBuildings;

        public IReadOnlyList<EnumOption<FireVehicleType>> VehicleTypes { get; } =
            FireCatalog.VehicleSpecs.Select(v => new EnumOption<FireVehicleType>(v.Type, v.Name)).ToArray();

        public IReadOnlyList<EnumOption<FireIncidentType>> IncidentTypes { get; } =
            Enum.GetValues<FireIncidentType>().Select(t => new EnumOption<FireIncidentType>(t, FireCatalog.IncidentLabel(t))).ToArray();

        public IReadOnlyList<EnumOption<FireIncidentSeverity>> Severities { get; } =
            Enum.GetValues<FireIncidentSeverity>().Select(s => new EnumOption<FireIncidentSeverity>(s, FireCatalog.SeverityLabel(s))).ToArray();

        public FireVehicleType SelectedVehicleType
        {
            get => selectedVehicleType;
            set { if (selectedVehicleType != value) { selectedVehicleType = value; Notify(); } }
        }

        public Guid? SelectedTargetBuildingId
        {
            get => selectedTargetBuildingId;
            set { if (selectedTargetBuildingId != value) { selectedTargetBuildingId = value; Notify(); RefreshCommands(); } }
        }

        public FireIncidentType SelectedIncidentType
        {
            get => selectedIncidentType;
            set { if (selectedIncidentType != value) { selectedIncidentType = value; Notify(); } }
        }

        public FireIncidentSeverity SelectedSeverity
        {
            get => selectedSeverity;
            set { if (selectedSeverity != value) { selectedSeverity = value; Notify(); } }
        }

        public Guid? SelectedIncidentId
        {
            get => selectedIncidentId;
            set { if (selectedIncidentId != value) { selectedIncidentId = value; Notify(); RefreshCommands(); } }
        }

        public bool AutoGenerateIncidents
        {
            get => CanRead && Context.City.Fire.AutoGenerateIncidents;
            set
            {
                if (!CanRead || Context.City.Fire.AutoGenerateIncidents == value) return;
                Run("Автогенерация ЧС", () => Context.City.Fire.AutoGenerateIncidents = value);
                Notify();
            }
        }

        public RelayCommand PersonnelCommand { get; }
        public RelayCommand AddVehicleCommand { get; }
        public RelayCommand ReportIncidentCommand { get; }
        public RelayCommand DispatchCommand { get; }

        public FireStationCardViewModel(MainViewModel city, Guid buildingId, Action<Guid?> openPersonnel)
            : base(city)
        {
            BuildingId = buildingId;
            this.openPersonnel = openPersonnel;

            PersonnelCommand = new RelayCommand(OpenPersonnel, () => IsEditable);
            AddVehicleCommand = new RelayCommand(
                () => Run("Добавление спецтехники", () => service.AddVehicle(Context, BuildingId, SelectedVehicleType)),
                () => IsEditable);
            ReportIncidentCommand = new RelayCommand(
                () => Run("Вызов МЧС", () =>
                {
                    if (!SelectedTargetBuildingId.HasValue) throw new InvalidOperationException("Выберите здание для вызова.");
                    service.ReportIncident(Context, SelectedTargetBuildingId.Value, SelectedIncidentType, SelectedSeverity);
                }, refreshResidents: true),
                () => IsEditable && SelectedTargetBuildingId.HasValue,
                () => City.ReportFailure("Вызов МЧС", "Выберите здание в списке (постройте хотя бы один дом или предприятие)."));
            DispatchCommand = new RelayCommand(
                () => Run("Отправка расчётов", () =>
                {
                    if (!SelectedIncidentId.HasValue) throw new InvalidOperationException("Выберите активное ЧС в таблице.");
                    int sent = service.DispatchCrews(Context, SelectedIncidentId.Value);
                    if (sent == 0) throw new InvalidOperationException("Нет свободных расчётов или дорожного маршрута.");
                }, refreshResidents: true),
                () => IsEditable && SelectedIncidentId.HasValue,
                () => City.ReportFailure("Отправка расчётов", "Выберите активное происшествие в таблице."));

            Refresh(true);
        }

        protected override void ReadSnapshot(bool force)
        {
            var station = FireStationService.Find(Context, BuildingId);
            var building = Context.City.Buildings.FirstOrDefault(b => b.Id == BuildingId);
            exists = station != null && building != null;
            if (!exists)
            {
                StationName = "Подразделение снесено";
                Summary = "Здание удалено с карты.";
                return;
            }

            var info = FireStationService.Describe(Context, BuildingId).First();
            StationName = info.Name;
            TypeLabel = info.TypeLabel;
            CellLabel = info.CellLabel;
            HasRoadLabel = info.HasRoad ? "подключена" : "нет дороги";
            StaffingLabel = info.StaffingLabel;
            Summary = $"{info.TypeLabel} · Техника: {info.VehiclesLabel} · Штат: {info.StaffingLabel}";

            IncidentsResolved = station!.Stats.IncidentsResolved;
            FiresExtinguished = station.Stats.FiresExtinguished;
            RescuesCompleted = station.Stats.RescuesCompleted;

            var incidentsById = Context.City.Fire.Incidents.ToDictionary(i => i.Id);
            var crewRows = Context.City.Fire.Crews
                .Where(c => c.StationBuildingId == BuildingId)
                .Select(c => new FireCrewRow(
                    c.Id,
                    FireCatalog.Vehicle(c.VehicleType).Name,
                    CrewStatusLabel(c.Status),
                    c.CurrentIncidentId is Guid incId && incidentsById.TryGetValue(incId, out var inc)
                        ? $"{FireCatalog.IncidentLabel(inc.Type)} ({inc.TargetBuildingName})"
                        : "В депо"))
                .ToArray();
            SetRows(ref crews, crewRows, nameof(Crews));

            var incidentRows = Context.City.Fire.Incidents
                .OrderBy(i => i.IsTerminal)
                .ThenByDescending(i => i.CreatedAt)
                .Take(30)
                .Select(i => new FireIncidentRow(
                    i.Id,
                    i.TargetBuildingName,
                    FireCatalog.IncidentLabel(i.Type),
                    FireCatalog.SeverityLabel(i.Severity),
                    IncidentStatusLabel(i.Status),
                    $"{i.ProgressPercent:F0}%",
                    i.AssignedCrewIds.Count))
                .ToArray();
            SetRows(ref incidents, incidentRows, nameof(Incidents));

            var fireStationIds = Context.City.Fire.Stations.Select(s => s.BuildingId).ToHashSet();
            var targets = Context.City.Buildings
                .Where(b => !fireStationIds.Contains(b.Id))
                .Select(b => new ModuleOption(b.Id, $"{b.Name} ({b.Cell.X},{b.Cell.Y})"))
                .ToArray();
            SetRows(ref targetBuildings, targets, nameof(TargetBuildings));
            if (!SelectedTargetBuildingId.HasValue || !targets.Any(t => t.Id == SelectedTargetBuildingId))
                SelectedTargetBuildingId = targets.FirstOrDefault()?.Id;

            var historyRows = station.History
                .AsEnumerable()
                .Reverse()
                .Select(h => new FireHistoryRow(h.Date.ToString("dd.MM HH:mm"), h.Message))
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
        }

        private void OpenPersonnel()
        {
            var orgId = Context.City.Personnel.Sites.FirstOrDefault(s => s.BuildingId == BuildingId)?.OrganizationId;
            openPersonnel(orgId);
        }

        private static string CrewStatusLabel(FireCrewStatus status) => status switch
        {
            FireCrewStatus.Idle => "На дежурстве",
            FireCrewStatus.EnRoute => "В пути на вызов",
            FireCrewStatus.OnScene => "Тушит / ликвидирует",
            FireCrewStatus.Returning => "Возвращается в часть",
            _ => "—"
        };

        private static string IncidentStatusLabel(FireIncidentStatus status) => status switch
        {
            FireIncidentStatus.Reported => "Ожидает расчёт",
            FireIncidentStatus.Dispatched => "Расчёт в пути",
            FireIncidentStatus.InProgress => "Ликвидация",
            FireIncidentStatus.Resolved => "Ликвидировано",
            FireIncidentStatus.Cancelled => "Отменено",
            _ => "—"
        };
    }

    public sealed record FireCrewRow(Guid Id, string VehicleName, string StatusLabel, string Assignment);
    public sealed record FireIncidentRow(Guid Id, string BuildingName, string TypeLabel, string SeverityLabel, string StatusLabel, string Progress, int CrewsCount);
    public sealed record FireHistoryRow(string Date, string Message);
    public sealed record EnumOption<T>(T Value, string Label);
}
