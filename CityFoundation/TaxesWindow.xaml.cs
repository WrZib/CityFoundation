using Library.Finance;
using Library.Models;
using Library.Simulation;
using System;
using System.Windows;
using System.Windows.Threading;

namespace CityFoundation;

public partial class TaxesWindow : Window
{
    private readonly World world;
    private readonly DispatcherTimer timer;

    public TaxesWindow(Window owner, World world)
    {
        InitializeComponent();

        Owner = owner;
        this.world = world;

        RefreshData();

        timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };

        timer.Tick += (_, _) => RefreshData();
        timer.Start();

        Closed += (_, _) => timer.Stop();
    }

    private void RefreshData()
    {
        var finance = world.City.Finance;

        TaxRateText.Text = finance.ResidentMonthlyTax.ToString("N2");

        WorkingResidentsText.Text = world.City.Residents.Count(resident =>
            resident.IsAlive &&
            resident.AgeAt(GameClock.Epoch) >= 18 &&
            resident.Employment != null).ToString();

        TaxIncomeText.Text = finance.Transactions
            .Where(transaction =>
                transaction.Type == TransactionType.Income &&
                transaction.Description == "Налог с работающих жителей")
            .Sum(transaction => transaction.Amount)
            .ToString("N2");

        TaxesGrid.ItemsSource = null;
        TaxesGrid.ItemsSource = finance.Transactions
            .Where(transaction =>
                transaction.Type == TransactionType.Income &&
                transaction.Description == "Налог с работающих жителей")
            .OrderByDescending(transaction => transaction.Date)
            .ToList();
    }
    private void SaveTaxRate_Click(object sender, RoutedEventArgs e)
    {
        if (!decimal.TryParse(TaxRateInput.Text, out decimal taxRate) ||
            taxRate < 0)
        {
            MessageBox.Show(
                "Введите корректную неотрицательную налоговую ставку.",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        world.City.Finance.ResidentMonthlyTax = taxRate;

        RefreshData();

        MessageBox.Show(
            "Налоговая ставка успешно изменена.",
            "Налоги",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
