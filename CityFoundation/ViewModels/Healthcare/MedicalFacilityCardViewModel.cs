using Library.Healthcare;
using Library.Models;

namespace CityFoundation.ViewModels.Healthcare;

public sealed class MedicalFacilityCardViewModel : ModuleViewModel
{
    private bool exists;
    private (long Healthcare, long Personnel, long Roads, long Minute)? last;

    public Guid BuildingId { get; }
    public string FacilityName { get; private set; } = "Учреждение";
    public string Summary { get; private set; } = "";

    // Данные для UI
    public string TypeLabel { get; private set; } = "";
    public string CellLabel { get; private set; } = "";
    public string HasRoadLabel { get; private set; } = "";
    public int Beds { get; private set; }
    public int Occupied { get; private set; }
    public int SlotsPerMinute { get; private set; }
    public double OccupancyPercent => Beds == 0 ? 0 : (double)Occupied / Beds * 100;
    public string OccupancyLabel => $"Занято {Occupied} из {Beds} коек";

    // Статистика
    public long Admissions { get; private set; }
    public long CallsServed { get; private set; }
    public long Deaths { get; private set; }

    // Списки для таблиц
    private IReadOnlyList<MedicalFacilityRow> history = [];
    public IReadOnlyList<MedicalFacilityRow> History => history;

    public RelayCommand BedCommand { get; }
    public RelayCommand PersonnelCommand { get; }

    protected override bool ObjectExists => exists;

    public MedicalFacilityCardViewModel(MainViewModel city, Guid id) : base(city)
    {
        BuildingId = id;
        BedCommand = new(ExecuteBed, CanExecuteBed);
        PersonnelCommand = new(() => { /* Здесь можно открыть кадры, если нужно */ }, () => IsEditable);
        Refresh(true);
    }

    private void ExecuteBed(object? param)
    {
        if (param as string == "Discharge")
            Run("Выписка", () => PatientService.Discharge(Context, BuildingId, Guid.Empty));
    }

    private bool CanExecuteBed(object? param) => IsEditable && Occupied > 0;

    protected override void ReadSnapshot(bool force)
    {
        var stamp = (Context.City.Healthcare.Revision, Context.City.Personnel.Revision, Context.RoadNetwork.Revision, Context.Clock.ElapsedTicks / TimeSpan.TicksPerMinute);
        if (!force && stamp == last) return;
        last = stamp;

        var facility = MedicalFacilityService.Find(Context, BuildingId);
        exists = facility != null;

        if (facility == null)
        {
            FacilityName = "Учреждение снесено";
            Summary = "Данные недоступны.";
            Notify(nameof(FacilityName)); Notify(nameof(Summary));
            return;
        }

        var summary = MedicalFacilityService.Describe(Context, BuildingId).FirstOrDefault();
        if (summary != null)
        {
            FacilityName = summary.Name;
            TypeLabel = summary.TypeLabel;
            CellLabel = summary.CellLabel;
            HasRoadLabel = summary.HasRoadLabel;
        }

        Beds = facility.Beds;
        Occupied = facility.Occupied;
        SlotsPerMinute = facility.SlotsPerMinute;
        Admissions = facility.Stats.Admissions;
        CallsServed = facility.Stats.CallsServed;
        Deaths = facility.Stats.Deaths;
        Summary = $"Койки: {Beds}, очередь: {facility.Queue.Count}";

        SetRows(ref history, facility.History.AsEnumerable().Reverse().Select(h => new MedicalFacilityRow(h.Date.ToString("dd.MM HH:mm"), h.TextMessage)).ToArray(), nameof(History));

        Notify(nameof(FacilityName)); Notify(nameof(Summary)); Notify(nameof(TypeLabel)); Notify(nameof(CellLabel));
        Notify(nameof(HasRoadLabel)); Notify(nameof(Beds)); Notify(nameof(Occupied)); Notify(nameof(SlotsPerMinute));
        Notify(nameof(OccupancyPercent)); Notify(nameof(OccupancyLabel));
        Notify(nameof(Admissions)); Notify(nameof(CallsServed)); Notify(nameof(Deaths));

        BedCommand.RaiseCanExecuteChanged();
    }

    protected override void RefreshCommands()
    {
        BedCommand.RaiseCanExecuteChanged();
        PersonnelCommand.RaiseCanExecuteChanged();
    }
}

public sealed record MedicalFacilityRow(string Date, string Message);