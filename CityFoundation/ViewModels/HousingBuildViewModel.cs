using System.ComponentModel;
using Library.Population;

namespace CityFoundation.ViewModels;

/// <summary>
/// Модель представления (ViewModel) для диалогового окна строительства жилого дома.
/// Управляет выбором этажности и формирует сводную информацию о будущем здании.
/// </summary>
public sealed class HousingBuildViewModel : INotifyPropertyChanged
{
    // Приватное поле для хранения выбранного количества этажей
    private int floors;

    // Тип строящегося жилого дома (многоквартирный или высотный)
    public HousingType Type { get; }

    // Список доступных вариантов этажности для выпадающего списка (ComboBox).
    public IReadOnlyList<int> FloorOptions { get; }

    /// <summary>
    /// Выбранное количество этажей. 
    /// При изменении уведомляет интерфейс о необходимости обновить свойство Floors и сводку (Summary).
    /// </summary>
    public int Floors
    {
        get => floors;
        set
        {
            floors = value;
            PropertyChanged?.Invoke(this, new(nameof(Floors)));
            PropertyChanged?.Invoke(this, new(nameof(Summary)));
        }
    }

    /// <summary>
    /// Заголовок окна, который зависит от типа здания.
    /// </summary>
    public string Title => Type == HousingType.HighRise ? "Высотный дом" : "Многоквартирный дом";

    /// <summary>
    /// Сводная информация о будущем доме. 
    /// Рассчитывает вместимость: 2 квартиры на этаж, по 6 жителей в каждой (итого 12 человек на этаж).
    /// </summary>
    public string Summary => $"Участок 1 клетка · квартир {Floors * 2}\nДо {Floors * 12} жителей, по одной семье в квартире.\nДве квартиры на этаж, до 6 человек в каждой.";

    /// <summary>
    /// Инициализирует модель представления и настраивает допустимый диапазон этажей в зависимости от типа дома.
    /// </summary>
    public HousingBuildViewModel(HousingType type)
    {
        Type = type;

        // Высотные дома могут быть от 6 до 9 этажей, обычные многоквартирные — от 2 до 5
        int min = type == HousingType.HighRise ? 6 : 2;
        int max = type == HousingType.HighRise ? 9 : 5;

        // Заполняем список доступных вариантов этажности и устанавливаем минимальное значение по умолчанию
        FloorOptions = Enumerable.Range(min, max - min + 1).ToArray(); floors = min;
    }

    /// <summary>
    /// Событие, уведомляющее интерфейс (UI) об изменении свойств.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;
}