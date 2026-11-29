using System.ComponentModel;
using Library.Population;

namespace CityFoundation.ViewModels;

public sealed class HousingBuildViewModel : INotifyPropertyChanged
{
    private int floors;
    public HousingType Type { get; }
    public IReadOnlyList<int> FloorOptions { get; }
    public int Floors { get => floors; set { floors = value; PropertyChanged?.Invoke(this, new(nameof(Floors))); PropertyChanged?.Invoke(this, new(nameof(Summary))); } }
    public string Title => Type == HousingType.HighRise ? "Высотный дом" : "Многоквартирный дом";
    public string Summary => $"Участок 1 клетка · квартир {Floors * 2}\nДо {Floors * 12} жителей, по одной семье в квартире.\nДве квартиры на этаж, до 6 человек в каждой.";
    public HousingBuildViewModel(HousingType type)
    {
        Type = type;
        int min = type == HousingType.HighRise ? 6 : 2;
        int max = type == HousingType.HighRise ? 9 : 5;
        FloorOptions = Enumerable.Range(min, max - min + 1).ToArray(); floors = min;
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
