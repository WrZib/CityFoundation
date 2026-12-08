using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Library.Commerce;
using Library.Models;

namespace CityFoundation;

//окно со списком коммерческих объектов города
public partial class CommerceWindow : Window
{
    private readonly World world;
    private readonly Action<CommerceType> placeFacility;
    private readonly Action<Guid> openCard;
    private readonly DispatcherTimer timer;

    public CommerceWindow(Window owner, World world, Action<CommerceType> placeFacility, Action<Guid> openCard)
    {
        InitializeComponent();
        Owner = owner;
        this.world = world;
        this.placeFacility = placeFacility;
        this.openCard = openCard;
        RefreshData();
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => RefreshData();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    //обновляет таблицу и общую сводку
    private void RefreshData()
    {
        var rows = CommerceService.Describe(world).Select(s => new FacilityRow(s.BuildingId, s.Name, s.TypeTitle,
            $"{s.Stock:F1} / {s.StockCapacity:F0}", $"{s.Revenue:N0} ₽", $"{s.Expenses:N0} ₽", s.CustomersServed,
            s.Workers, s.Enabled ? "Открыта" : "Закрыта")).ToList();
        FacilitiesGrid.ItemsSource = rows;
        var state = world.City.Commerce;
        SummaryText.Text = $"Коммерческих объектов: {state.Facilities.Count} · " +
            $"выручка: {state.TotalRevenue:N0} ₽ · расходы: {state.TotalExpenses:N0} ₽";
    }

    private void BuildShop_Click(object sender, RoutedEventArgs e) => StartPlace(CommerceType.Shop);
    private void BuildCafe_Click(object sender, RoutedEventArgs e) => StartPlace(CommerceType.Cafe);
    private void BuildGas_Click(object sender, RoutedEventArgs e) => StartPlace(CommerceType.GasStation);

    //передаёт выбранный тип в главное окно для размещения на карте
    private void StartPlace(CommerceType type)
    {
        placeFacility(type);
        MessageText.Text = "Режим размещения включён. Щёлкните по свободной клетке рядом с дорогой.";
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshData();

    private void Focus_Click(object sender, RoutedEventArgs e) => OpenSelected();

    private void FacilitiesGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenSelected();

    //открывает карточку выбранного объекта
    private void OpenSelected()
    {
        if (FacilitiesGrid.SelectedItem is not FacilityRow row) { MessageText.Text = "Выберите объект в таблице."; return; }
        if (CommerceService.Find(world, row.Id) == null)
        {
            MessageText.Text = "Объект больше не существует.";
            RefreshData();
            return;
        }
        openCard(row.Id);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    //строка таблицы коммерческих объектов
    private sealed record FacilityRow(Guid Id, string Building, string Type, string Stock, string Revenue,
        string Expenses, int Customers, int Workers, string Status);
}
