
using System.Windows;
using System.Windows.Threading;
using Library.Models;

namespace CityFoundation;

public partial class BudgetWindow : Window
{
    private readonly World world;
    private readonly DispatcherTimer timer;

    public BudgetWindow(Window owner, World world)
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

        BalanceText.Text = finance.Balance.ToString("N2");
        IncomeText.Text = finance.TotalIncome.ToString("N2");
        ExpensesText.Text = finance.TotalExpenses.ToString("N2");
        ResultText.Text = finance.BalanceResult.ToString("N2");

        TransactionsGrid.ItemsSource = null;
        TransactionsGrid.ItemsSource = finance.Transactions
            .OrderByDescending(transaction => transaction.Date)
            .ToList();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
