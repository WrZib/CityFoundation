using Library.Education;
using Library.Models;

namespace CityFoundation.ViewModels.Education;

public sealed class EducationFacilityListViewModel : ModuleViewModel
{
    private IReadOnlyList<EducationFacilitySummary> facilities = [];
    private Guid? selectedId;
    private (long Edu, long City, long Roads, long Minute)? last;

    public IReadOnlyList<EducationFacilitySummary> Facilities => facilities;
    public string Summary => facilities.Count == 0 ? "Постройте первую школу." : $"Учебных заведений: {facilities.Count}";

    public Guid? SelectedId
    {
        get => selectedId;
        set { selectedId = value; RefreshCommands(); }
    }

    public RelayCommand OpenCommand { get; }
    public RelayCommand FocusCommand { get; }

    public EducationFacilityListViewModel(MainViewModel city, Action<Guid> openCard, Action<Guid> focusMap) : base(city)
    {
        OpenCommand = new(() => openCard(SelectedId!.Value), () => IsEditable && SelectedId.HasValue);
        FocusCommand = new(() => focusMap(SelectedId!.Value), () => IsEditable && SelectedId.HasValue);
        Refresh(true);
    }

    protected override void ReadSnapshot(bool force)
    {
        var stamp = (Context.City.Education.Revision, Context.City.Revision, Context.RoadNetwork.Revision, Context.Clock.ElapsedTicks / TimeSpan.TicksPerMinute);
        if (!force && last == stamp) return;
        last = stamp;

        var selected = selectedId;
        SetRows(ref facilities, EducationFacilityService.Describe(Context), nameof(Facilities));
        selectedId = facilities.Any(f => f.BuildingId == selected) ? selected : facilities.FirstOrDefault()?.BuildingId;
        Notify(nameof(SelectedId));
        Notify(nameof(Summary));
    }

    protected override void RefreshCommands()
    {
        OpenCommand.RaiseCanExecuteChanged();
        FocusCommand.RaiseCanExecuteChanged();
    }
}