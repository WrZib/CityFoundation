using Library.Textile;

namespace CityFoundation.ViewModels.Textile;

public sealed class TextileFactoryListViewModel : ModuleViewModel
{
    private IReadOnlyList<FactoryRow> factories = [];
    private Guid? selectedId;
    private bool refreshing;
    private (long Textile, long Personnel, long Roads, long Minute)? last;

    public IReadOnlyList<FactoryRow> Factories => factories;
    public string Summary => factories.Count == 0
        ? "Постройте первую фабрику в категории «Промышленность»."
        : $"Текстильных предприятий: {factories.Count}";

    public Guid? SelectedId
    {
        get => selectedId;
        set { selectedId = value; if (!refreshing) RefreshCommands(); }
    }

    public RelayCommand OpenCommand { get; }
    public RelayCommand FocusCommand { get; }
    public RelayCommand PersonnelCommand { get; }

    public TextileFactoryListViewModel(MainViewModel city, Action<Guid> open, Action<Guid> focus, Action<Guid> personnel) : base(city)
    {
        OpenCommand = new(() => open(Selection()!.Id), HasSelection);
        FocusCommand = new(() => focus(Selection()!.Id), HasSelection);
        PersonnelCommand = new(() => personnel(Selection()!.OrganizationId), HasSelection);
        Refresh(true);
    }

    protected override void ReadSnapshot(bool force)
    {
        var stamp = (Context.City.Textile.Revision, Context.City.Personnel.Revision, Context.RoadNetwork.Revision,
            Context.Clock.ElapsedTicks / TimeSpan.TicksPerMinute);
        if (!force && last == stamp) return;
        last = stamp;
        var selected = selectedId;
        refreshing = true;
        try
        {
            SetRows(ref factories, TextileFactoryService.Describe(Context)
                .Select(f => new FactoryRow(f.BuildingId, f.OrganizationId, f.Name, $"{f.Cell.X}, {f.Cell.Y}",
                    FactoryState(f), $"{f.Employed}/{f.Seats} · {f.StaffingPercent:F0}%", f.ActiveOrders, f.LastMinuteWork)).ToArray(),
                nameof(Factories));
            selectedId = factories.Any(f => f.Id == selected) ? selected : factories.FirstOrDefault()?.Id;
            Notify(nameof(SelectedId));
            Notify(nameof(Summary));
        }
        finally { refreshing = false; }
    }

    protected override void RefreshCommands()
    {
        OpenCommand.RaiseCanExecuteChanged();
        FocusCommand.RaiseCanExecuteChanged();
        PersonnelCommand.RaiseCanExecuteChanged();
    }

    private FactoryRow? Selection() => factories.FirstOrDefault(f => f.Id == selectedId);
    private bool HasSelection() => IsEditable && Selection() != null;

    internal static string FactoryState(TextileFactorySummary factory) => factory.LastMinuteWork > 0 ? "Выполняет заказы" :
        factory.ActiveOrders > 0 ? "Ожидает обработки" : factory.OpenOrders > 0 ? "Есть черновики или паузы" : "Нет заказов";
}

public sealed record FactoryRow(Guid Id, Guid OrganizationId, string Name, string Location, string Status,
    string Staffing, int ActiveOrders, int WorkRate);
