using System.Collections.ObjectModel;
using System.ComponentModel;
using Library.Population;

namespace CityFoundation.ViewModels;

public sealed record HousingBrowserRow(Guid Id, string Name, int Floors, string Population, string Wear, string Cell);

public sealed class HousingBrowserViewModel : INotifyPropertyChanged
{
    private readonly MainViewModel city;
    private HousingBrowserRow? selected;
    public ObservableCollection<HousingBrowserRow> Homes { get; } = new();
    public HousingBrowserRow? Selected
    {
        get => selected;
        set { selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); OpenCommand.RaiseCanExecuteChanged(); FocusCommand.RaiseCanExecuteChanged(); }
    }
    public RelayCommand OpenCommand { get; }
    public RelayCommand FocusCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public HousingBrowserViewModel(MainViewModel city, Action<Guid> open, Action<Guid> focus)
    {
        this.city = city;
        OpenCommand = new(() => open(Selected!.Id), () => city.IsReady && Selected != null);
        FocusCommand = new(() => focus(Selected!.Id), () => city.IsReady && Selected != null);
        RefreshCommand = new(Refresh, () => city.IsReady);
        Refresh();
    }
    public void Refresh()
    {
        if (!city.IsReady) return;
        var id = Selected?.Id;
        Homes.Clear();
        foreach (var home in city.World!.City.Buildings.Where(b => b.Kind == BuildingKind.Home).OrderBy(b => b.Name))
        {
            var metrics = HousingService.Describe(city.World, home);
            Homes.Add(new(home.Id, home.Name, metrics.Floors, $"{metrics.Residents}/{metrics.ResidentCapacity}",
                home.Housing == null ? "—" : $"{metrics.Wear:F1}%", $"{home.Cell.X}, {home.Cell.Y}"));
        }
        Selected = Homes.FirstOrDefault(h => h.Id == id) ?? Homes.FirstOrDefault();
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
