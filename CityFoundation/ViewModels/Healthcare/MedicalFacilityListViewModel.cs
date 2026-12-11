using Library.Healthcare;
using Library.Models;

namespace CityFoundation.ViewModels.Healthcare;

public sealed class MedicalFacilityListViewModel : ModuleViewModel
{
    private IReadOnlyList<MedicalFacilitySummary> facilities = [];
    private Guid? selectedId;
    private (long Healthcare, long Personnel, long Roads, long Minute)? last;

    public IReadOnlyList<MedicalFacilitySummary> Facilities => facilities;
    public string Summary => facilities.Count == 0
        ? "Постройте первое учреждение в категории «Службы»."
        : $"Медицинских учреждений: {facilities.Count}";

    public Guid? SelectedId
    {
        get => selectedId;
        set { selectedId = value; RefreshCommands(); }
    }

    public RelayCommand OpenCommand { get; }
    public RelayCommand FocusCommand { get; }
    public RelayCommand PersonnelCommand { get; }

    public MedicalFacilityListViewModel(MainViewModel city, Action<Guid> openCard, Action<Guid> focusMap, Action<Guid>? personnel = null)
        : base(city)
    {
        OpenCommand = new(() => openCard(SelectedId!.Value), () => IsEditable && SelectedId.HasValue);
        FocusCommand = new(() => focusMap(SelectedId!.Value), () => IsEditable && SelectedId.HasValue);
        PersonnelCommand = new(() => personnel?.Invoke(SelectedId!.Value), () => personnel != null && IsEditable && SelectedId.HasValue);
        Refresh(true);
    }

    protected override void ReadSnapshot(bool force)
    {
        var stamp = (Context.City.Healthcare.Revision, Context.City.Personnel.Revision, Context.RoadNetwork.Revision, Context.Clock.ElapsedTicks / TimeSpan.TicksPerMinute);
        if (!force && last == stamp) return;
        last = stamp;

        var selected = selectedId;
        SetRows(ref facilities, MedicalFacilityService.Describe(Context), nameof(Facilities));
        selectedId = facilities.Any(f => f.BuildingId == selected) ? selected : facilities.FirstOrDefault()?.BuildingId;

        Notify(nameof(SelectedId));
        Notify(nameof(Summary));
    }

    protected override void RefreshCommands()
    {
        OpenCommand.RaiseCanExecuteChanged();
        FocusCommand.RaiseCanExecuteChanged();
        PersonnelCommand.RaiseCanExecuteChanged();
    }
}