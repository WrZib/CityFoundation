using System.ComponentModel;
using Library.Population;

namespace CityFoundation.ViewModels;

public sealed class HousingCardViewModel : INotifyPropertyChanged
{
    private readonly MainViewModel city;
    private readonly Guid id;
    public string Details { get; private set; } = "";
    public RelayCommand SettleCommand { get; }
    public RelayCommand RepairCommand { get; }
    public HousingCardViewModel(MainViewModel city, Guid id)
    {
        this.city = city; this.id = id;
        SettleCommand = new(() => { if (Home() is { } home) city.SettleFamily(home.Cell); Refresh(); }, () => city.IsReady && Home() != null);
        RepairCommand = new(() => { city.RepairHome(id); Refresh(); }, () => city.IsReady && Home()?.Housing is { Wear: > 0 });
        Refresh();
    }
    private CityBuilding? Home() => city.World?.City.Buildings.FirstOrDefault(b => b.Id == id && b.Kind == BuildingKind.Home);
    public void Refresh()
    {
        if (city.IsBusy) return;
        string text;
        if (Home() is not { } home) text = "Здание снесено или выбран другой мир.";
        else
        {
            var metrics = HousingService.Describe(city.World!, home);
            text = $"{home.Name}\n\nУчасток 1 клетка · этажей {metrics.Floors}\n" +
                $"Семей {metrics.Households} · квартир {metrics.Apartments}\nСвободных квартир {metrics.FreeApartments}\n" +
                $"Жителей {metrics.Residents} / {metrics.ResidentCapacity}\nПлощадь {metrics.FloorAreaSquareMeters:F0} м²\n\n" +
                (home.Housing == null ? "Дом из прежнего сохранения, без модели износа.\n" :
                $"Построен {home.Housing.BuiltOn:dd.MM.yyyy}\nИзнос {metrics.Wear:F2}% · {(metrics.Habitable ? "пригоден для проживания" : "требуется капитальный ремонт")}\n") +
                $"\nРасчётная потребность за сутки\nВода {metrics.WaterCubicMetersPerDay:F1} м³\nЭлектричество {metrics.ElectricityKwhPerDay:F1} кВт·ч\nОтходы {metrics.WasteKgPerDay:F1} кг";
            if (home.Housing != null)
                text += "\n\nЗаселённость этажей\n" + string.Join("\n", HousingService.GetApartments(city.World!, home)
                    .GroupBy(a => a.Floor).Select(floor => $"{floor.Key} этаж · жителей {floor.Sum(a => a.ResidentIds.Count)} · квартир занято {floor.Count(a => a.HouseholdId != null)}/{floor.Count()}"));
        }
        if (Details != text) { Details = text; PropertyChanged?.Invoke(this, new(nameof(Details))); }
        SettleCommand.RaiseCanExecuteChanged(); RepairCommand.RaiseCanExecuteChanged();
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
