using System.Collections.ObjectModel;
using System.ComponentModel;
using Library.Population;

namespace CityFoundation.ViewModels;

/// <summary>
/// Строка таблицы (DTO), содержащая краткую информацию о жилом доме для отображения в интерфейсе.
/// </summary>
public sealed record HousingBrowserRow(Guid Id, string Name, int Floors, string Population, string Wear, string Cell);

/// <summary>
/// Модель представления (ViewModel) для окна со списком жилых домов.
/// Отвечает за загрузку данных о домах из игрового мира, поддержание текущего выделения 
/// и обработку команд (открыть карточку, найти на карте, обновить).
/// </summary>
public sealed class HousingBrowserViewModel : INotifyPropertyChanged
{
    private readonly MainViewModel city;
    private HousingBrowserRow? selected;

    /// <summary>Коллекция жилых домов для привязки к таблице (DataGrid).</summary>
    public ObservableCollection<HousingBrowserRow> Homes { get; } = new();

    /// <summary>
    /// Выбранный в данный момент дом. 
    /// При изменении оповещает интерфейс и обновляет доступность команд (OpenCommand, FocusCommand).
    /// </summary>
    public HousingBrowserRow? Selected
    {
        get => selected;
        set
        {
            selected = value;
            PropertyChanged?.Invoke(this, new(nameof(Selected)));
            OpenCommand.RaiseCanExecuteChanged();
            FocusCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Открытие карточки выбранного дома.
    /// </summary>
    public RelayCommand OpenCommand { get; }

    /// <summary>
    /// Центрирование карты на выбранном доме.
    /// </summary>
    public RelayCommand FocusCommand { get; }

    /// <summary>
    /// Обновление списка домов.
    /// </summary>
    public RelayCommand RefreshCommand { get; }

    /// <summary>
    /// Инициализирует модель представления и настраивает команды.
    /// </summary>
    public HousingBrowserViewModel(MainViewModel city, Action<Guid> open, Action<Guid> focus)
    {
        this.city = city;

        // Команды доступны только если город инициализирован (IsReady) и выбран хотя бы один дом
        OpenCommand = new(() => open(Selected!.Id), () => city.IsReady && Selected != null);
        FocusCommand = new(() => focus(Selected!.Id), () => city.IsReady && Selected != null);
        RefreshCommand = new(Refresh, () => city.IsReady);

        // Первичная загрузка данных при создании
        Refresh();
    }

    /// <summary>
    /// Обновляет список домов из текущего состояния игрового мира.
    /// Сохраняет текущее выделение, если дом с таким ID все еще существует.
    /// </summary>
    public void Refresh()
    {
        // Если мир еще не загружен, прерываем обновление
        if (!city.IsReady) return;

        // Запоминаем ID выбранного дома, чтобы восстановить выделение после обновления
        var id = Selected?.Id;

        Homes.Clear();

        // Получаем все жилые дома, сортируем по имени и формируем строки для таблицы
        foreach (var home in city.World!.City.Buildings.Where(b => b.Kind == BuildingKind.Home).OrderBy(b => b.Name))
        {
            // Получаем актуальные метрики дома (количество жителей, площадь, износ и т.д.)
            var metrics = HousingService.Describe(city.World, home);

            Homes.Add(new(
                home.Id,
                home.Name,
                metrics.Floors,
                $"{metrics.Residents}/{metrics.ResidentCapacity}",
                home.Housing == null ? "—" : $"{metrics.Wear:F1}%", // Если Housing нет, показываем прочерк
                $"{home.Cell.X}, {home.Cell.Y}"
            ));
        }

        // Восстанавливаем выделение по старому ID, или выделяем первый дом в списке по умолчанию
        Selected = Homes.FirstOrDefault(h => h.Id == id) ?? Homes.FirstOrDefault();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}