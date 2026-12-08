using System.Windows;
using System.Windows.Threading;
using Library.Commerce;
using Library.Models;
using CityFoundation.ViewModels;

namespace CityFoundation;

//карточка одной коммерческой точки
public partial class CommerceCardWindow : Window
{
    private readonly ViewModels.MainViewModel viewModel;
    private readonly World world;
    private readonly Guid buildingId;
    private readonly DispatcherTimer timer;

    public CommerceCardWindow(Window owner, ViewModels.MainViewModel viewModel, Guid buildingId)
    {
        InitializeComponent();
        Owner = owner;
        this.viewModel = viewModel;
        world = viewModel.World!;
        this.buildingId = buildingId;
        RefreshData();
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => RefreshData();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    //показывает актуальные данные точки
    private void RefreshData()
    {
        var facility = CommerceService.Find(world, buildingId);
        var building = world.City.Buildings.FirstOrDefault(b => b.Id == buildingId);
        if (facility == null || building == null)
        {
            NameText.Text = "Объект снесён";
            TypeText.Text = "";
            ToggleButton.IsEnabled = false;
            RestockButton.IsEnabled = false;
            return;
        }
        var profile = CommerceCatalog.Get(facility.Type);
        NameText.Text = building.Name;
        TypeText.Text = $"{profile.Title} · товар: {profile.Product.Name}";
        StockText.Text = $"Остаток на складе: {facility.Stock:F1} / {facility.StockCapacity:F0} {profile.Product.Unit}";
        RevenueText.Text = $"Выручка: {facility.Revenue:N0} ₽";
        ExpensesText.Text = $"Расходы: {facility.Expenses:N0} ₽";
        CustomersText.Text = $"Обслужено покупателей: {facility.CustomersServed}";
        int workers = world.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == buildingId);
        WorkersText.Text = $"Сотрудники: {workers} из {profile.RequiredStaff}";
        StatusText.Text = facility.Enabled ? "Состояние: открыта" : "Состояние: закрыта";
        ToggleButton.Content = facility.Enabled ? "Закрыть точку" : "Открыть точку";
        ToggleButton.IsEnabled = true;
        RestockButton.IsEnabled = facility.Stock < facility.StockCapacity - 0.0001;
        MessageText.Text = "";
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        var facility = CommerceService.Find(world, buildingId);
        if (facility == null) return;
        viewModel.SetCommerceEnabled(buildingId, !facility.Enabled);
        RefreshData();
    }

    private void Restock_Click(object sender, RoutedEventArgs e)
    {
        viewModel.RestockCommerce(buildingId);
        RefreshData();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
