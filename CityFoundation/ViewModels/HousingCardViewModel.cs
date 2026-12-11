using System.ComponentModel;
using Library.Population;

namespace CityFoundation.ViewModels;

/// <summary>
/// Модель представления (ViewModel) для окна карточки жилого дома.
/// Формирует подробный текстовый отчет о состоянии здания (метрики, заселенность этажей) 
/// и предоставляет команды для заселения новых семей и ремонта.
/// </summary>
public sealed class HousingCardViewModel : INotifyPropertyChanged
{
    private readonly MainViewModel city;
    private readonly Guid id;

    // Форматированный текст с подробной информацией о доме для отображения в UI.
    public string Details { get; private set; } = "";

    // Команда для заселения новой семьи в выбранный дом.
    public RelayCommand SettleCommand { get; }

    // Команда для запуска ремонта (снижения износа) дома.
    public RelayCommand RepairCommand { get; }

    /// <summary>
    /// Инициализирует модель представления.
    /// </summary>
    public HousingCardViewModel(MainViewModel city, Guid id)
    {
        this.city = city; this.id = id;

        // Инициализация команды заселения: проверяет наличие дома и готовность города, заселяет семью и обновляет данные
        SettleCommand = new(() => { if (Home() is { } home) city.SettleFamily(home.Cell); Refresh(); }, () => city.IsReady && Home() != null);

        // Инициализация команды ремонта: доступна только если у дома есть износ больше нуля
        RepairCommand = new(() => { city.RepairHome(id); Refresh(); }, () => city.IsReady && Home()?.Housing is { Wear: > 0 });

        // Первичное заполнение данных при открытии окна
        Refresh();
    }

    /// <summary>
    /// Вспомогательный метод для поиска здания в мире по его ID. Возвращает null, если дом снесен.
    /// </summary>
    private CityBuilding? Home() => city.World?.City.Buildings.FirstOrDefault(b => b.Id == id && b.Kind == BuildingKind.Home);

    /// <summary>
    /// Обновляет текстовую информацию о доме (Details) и состояния команд.
    /// Вызывается при открытии окна и по таймеру (раз в секунду).
    /// </summary>
    public void Refresh()
    {
        // Если город занят (например, идет симуляция) — не обновляем данные, чтобы избежать конфликтов
        if (city.IsBusy) return;

        string text;

        // Если дома больше нет в городе
        if (Home() is not { } home)
            text = "Здание снесено или выбран другой мир.";
        else
        {
            // Получаем актуальные метрики дома (жители, площадь, износ и т.д.)
            var metrics = HousingService.Describe(city.World!, home);

            // Формируем основной блок с информацией о доме
            text = $"{home.Name}\n\nУчасток 1 клетка · этажей {metrics.Floors}\n" +
                $"Семей {metrics.Households} · квартир {metrics.Apartments}\nСвободных квартир {metrics.FreeApartments}\n" +
                $"Жителей {metrics.Residents} / {metrics.ResidentCapacity}\nПлощадь {metrics.FloorAreaSquareMeters:F0} м²\n\n" +

                // Проверка на старые сохранения, где у дома может не быть модели износа (Housing)
                (home.Housing == null ? "Дом из прежнего сохранения, без модели износа.\n" :
                $"Построен {home.Housing.BuiltOn:dd.MM.yyyy}\nИзнос {metrics.Wear:F2}% · {(metrics.Habitable ? "пригоден для проживания" : "требуется капитальный ремонт")}\n") +

                // Блок с расчетным потреблением ресурсов
                $"\nРасчётная потребность за сутки\nВода {metrics.WaterCubicMetersPerDay:F1} м³\nЭлектричество {metrics.ElectricityKwhPerDay:F1} кВт·ч\nОтходы {metrics.WasteKgPerDay:F1} кг";

            if (city.World!.City.Incidents.HasOdor(home.Cell))
                text += "\n\nНеприятный запах. Заселение приостановлено до уборки свалки.";

            // Блок детальной заселенности по этажам (только если есть модель)
            if (home.Housing != null)
                text += "\n\nЗаселённость этажей\n" + string.Join("\n",
                    HousingService.GetApartments(city.World!, home)
                        // Группируем квартиры по этажам
                        .GroupBy(a => a.Floor)
                        // Для каждого этажа считаем: номер, общее число жителей и количество занятых квартир из общего числа
                        .Select(floor => $"{floor.Key} этаж · жителей {floor.Sum(a => a.ResidentIds.Count)} · квартир занято {floor.Count(a => a.HouseholdId != null)}/{floor.Count()}"));
        }

        // Если текст изменился, уведомляем интерфейс (чтобы избежать лишних перерисовок UI)
        if (Details != text) { Details = text; PropertyChanged?.Invoke(this, new(nameof(Details))); }

        // Проверяем, не изменились ли условия доступности кнопок (например, дом отремонтировали и Wear стал 0)
        SettleCommand.RaiseCanExecuteChanged(); RepairCommand.RaiseCanExecuteChanged();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
