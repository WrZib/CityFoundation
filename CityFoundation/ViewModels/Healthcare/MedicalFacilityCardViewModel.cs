using Library.Healthcare;
using Library.Models;
using Library.Population;
using System.Collections.ObjectModel;

namespace CityFoundation.ViewModels.Healthcare;

public sealed class MedicalFacilityCardViewModel : ModuleViewModel
{
    private bool exists;
    private (long Healthcare, long Personnel, long Roads, long Minute)? last;

    public Guid BuildingId { get; }
    public string FacilityName { get; private set; } = "Учреждение";
    public string Summary { get; private set; } = "";

    // Обзор
    public string TypeLabel { get; private set; } = "";
    public string CellLabel { get; private set; } = "";
    public string HasRoadLabel { get; private set; } = "";
    public long Admissions { get; private set; }
    public long CallsServed { get; private set; }
    public long Deaths { get; private set; }
    public string StatsLabel => "Статистика учреждения";

    // Койки
    public int Beds { get; private set; }
    public int Occupied { get; private set; }
    public int SlotsPerMinute { get; private set; }
    public double OccupancyPercent => Beds == 0 ? 0 : (double)Occupied / Beds * 100;
    public string OccupancyLabel => $"Занято {Occupied} из {Beds} коек";

    // Списки
    public ObservableCollection<DepartmentRow> Departments { get; } = new();
    public ObservableCollection<PatientRow> Queue { get; } = new();
    public ObservableCollection<PatientRow> EmergencyQueue { get; } = new();
    public ObservableCollection<CrewRow> Crews { get; } = new();
    public ObservableCollection<HistoryRow> History { get; } = new();

    // Сводки
    public string AmbulanceSummary => $"Бригад приписано: {Crews.Count}";
    public Guid? CrewId { get; set; } // Для выделения в списке

    // Команды
    public RelayCommand BedCommand { get; }
    public RelayCommand QueueCommand { get; }
    public RelayCommand CrewCommand { get; }
    public RelayCommand PersonnelCommand { get; }

    protected override bool ObjectExists => exists;

    public MedicalFacilityCardViewModel(MainViewModel city, Guid id, Action<Guid> personnel) : base(city)
    {
        BuildingId = id;
        BedCommand = new(ExecuteBed, _ => IsEditable);
        QueueCommand = new(ExecuteQueue, _ => IsEditable);
        CrewCommand = new(ExecuteCrew, _ => IsEditable);
        PersonnelCommand = new(() => personnel(BuildingId), () => IsEditable && exists);
        Refresh(true);
    }

    private void ExecuteBed(object? param)
    {
        // Простая логика для кнопок "Госпитализировать/Выписать"
        if (param as string == "Discharge" && Occupied > 0)
            Run("Выписка", () => PatientService.Discharge(Context, BuildingId, Guid.Empty));
    }

    private void ExecuteQueue(object? param) { /* Пока пусто */ }
    private void ExecuteCrew(object? param) { /* Пока пусто */ }

    protected override void ReadSnapshot(bool force)
    {
        var stamp = (Context.City.Healthcare.Revision, Context.City.Personnel.Revision, Context.RoadNetwork.Revision, Context.Clock.ElapsedTicks / TimeSpan.TicksPerMinute);
        if (!force && stamp == last) return;
        last = stamp;

        var facility = MedicalFacilityService.Find(Context, BuildingId);
        exists = facility != null;

        if (facility == null) return;

        var building = Context.City.Buildings.First(b => b.Id == BuildingId);
        FacilityName = building.Name;
        TypeLabel = HealthcareCatalog.Profile(facility.Type).Name;
        CellLabel = $"{building.Cell.X},{building.Cell.Y}";
        HasRoadLabel = Context.RoadNetwork.Roads.ContainsKey(building.Entrance) ? "да" : "нет";

        Beds = facility.Beds;
        Occupied = facility.Occupied;
        SlotsPerMinute = facility.SlotsPerMinute;
        Admissions = facility.Stats.Admissions;
        CallsServed = facility.Stats.CallsServed;
        Deaths = facility.Stats.Deaths;

        Summary = $"Койки: {Occupied}/{Beds} · Очередь: {facility.Queue.Count} · Экстренные: {facility.EmergencyQueue.Count}";

        // 1. Отделения
        Departments.Clear();
        foreach (var dept in facility.Departments)
        {
            var specName = dept.ToString();
            var seats = Context.City.Personnel.Positions
                .Where(p => p.SiteId == Context.City.Personnel.Sites.FirstOrDefault(s => s.BuildingId == BuildingId)?.Id)
                .Count();
            var staff = Context.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == BuildingId);

            Departments.Add(new DepartmentRow(
                Name: dept.ToString(),
                Specialization: HealthcareCatalog.DepartmentToName(dept),
                Staff: staff,
                Seats: seats
            ));
        }

        // 2. Очереди (Обычная)
        Queue.Clear();
        foreach (var id in facility.Queue)
        {
            var p = Context.City.Residents.FirstOrDefault(r => r.Id == id);
            if (p != null)
            {
                Queue.Add(new PatientRow(p.Name, "Ожидает", "—", "Обычный"));
            }
        }

        // 3. Очереди (Экстренная)
        EmergencyQueue.Clear();
        foreach (var id in facility.EmergencyQueue)
        {
            var p = Context.City.Residents.FirstOrDefault(r => r.Id == id);
            if (p != null)
            {
                var call = Context.City.Healthcare.Calls.FirstOrDefault(c => c.PatientResidentId == id && !c.Terminal);
                string severity = call != null ? HealthcareCatalog.SeverityName(call.Severity) : "—";

                EmergencyQueue.Add(new PatientRow(p.Name, "Ждет койку", "—", severity));
            }
        }

        // 4. Бригады
        Crews.Clear();
        foreach (var crew in Context.City.Healthcare.Crews.Where(c => c.FacilityId == BuildingId))
        {
            var vehicle = Context.City.Vehicles.FirstOrDefault(v => v.Id == crew.VehicleId);
            string status = crew.Status switch
            {
                CrewStatus.NotOnCall => "На базе",
                CrewStatus.OnTheWay => "В пути",
                CrewStatus.OnCall => "На вызове",
                CrewStatus.Transporting => "Везет пациента",
                CrewStatus.CrewReturn => "Возвращается",
                _ => crew.Status.ToString()
            };

            // Переводим тип машины на русский
            string kindLabel = crew.Kind switch
            {
                AmbulanceKind.Basic => "Простая",
                AmbulanceKind.Emergency => "Экстренная",
                AmbulanceKind.Resuscitation => "Реанимация",
                _ => crew.Kind.ToString()
            };

            Crews.Add(new CrewRow(
                Id: crew.Id,
                Name: $"Бригада {Crews.Count + 1}",
                KindLabel: kindLabel,
                StatusLabel: status,
                Vehicle: vehicle?.Id.ToString().Substring(0, 4) ?? "—",
                CallLabel: crew.CurrentCallId?.ToString().Substring(0, 4) ?? "—"
            ));
        }

        // 5. История
        History.Clear();
        foreach (var h in facility.History.OrderByDescending(x => x.Date))
        {
            History.Add(new HistoryRow(h.Date.ToString("dd.MM HH:mm"), h.TextMessage));
        }

        // Оповещаем UI
        Notify(nameof(FacilityName)); Notify(nameof(Summary)); Notify(nameof(TypeLabel)); Notify(nameof(CellLabel));
        Notify(nameof(HasRoadLabel)); Notify(nameof(Beds)); Notify(nameof(Occupied)); Notify(nameof(SlotsPerMinute));
        Notify(nameof(OccupancyPercent)); Notify(nameof(OccupancyLabel)); Notify(nameof(Admissions));
        Notify(nameof(CallsServed)); Notify(nameof(Deaths)); Notify(nameof(AmbulanceSummary));

        BedCommand.RaiseCanExecuteChanged();
        PersonnelCommand.RaiseCanExecuteChanged();
    }

    protected override void RefreshCommands()
    {
        BedCommand.RaiseCanExecuteChanged();
        PersonnelCommand.RaiseCanExecuteChanged();
    }
}

public sealed record DepartmentRow(string Name, string Specialization, int Staff, int Seats);
public sealed record PatientRow(string Name, string StatusLabel, string Waiting, string Priority);
public sealed record CrewRow(Guid Id, string Name, string KindLabel, string StatusLabel, string Vehicle, string CallLabel);
public sealed record HistoryRow(string Date, string Message);