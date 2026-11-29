using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CityFoundation.ViewModels;

namespace CityFoundation;

public sealed class HousingCardWindow : Window
{
    public HousingCardWindow(Window owner, HousingCardViewModel model)
    {
        Owner = owner; DataContext = model; Title = "Жилой дом"; Width = 370; Height = 560;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = owner.Left + Math.Max(0, owner.ActualWidth - Width - 20);
        Top = owner.Top + 65;
        ShowActivated = false;
        var panel = new StackPanel { Margin = new Thickness(18) };
        var details = new TextBlock { TextWrapping = TextWrapping.Wrap };
        details.SetBinding(TextBlock.TextProperty, nameof(model.Details)); panel.Children.Add(details);
        var settle = new Button { Content = "Заселить семью", Margin = new Thickness(0, 14, 0, 6), Padding = new Thickness(8) };
        settle.SetBinding(Button.CommandProperty, nameof(model.SettleCommand)); panel.Children.Add(settle);
        var repair = new Button { Content = "Ремонт · снизить износ на 25%", Padding = new Thickness(8) };
        repair.SetBinding(Button.CommandProperty, nameof(model.RepairCommand)); panel.Children.Add(repair);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => model.Refresh(); timer.Start();
        Closed += (_, _) => timer.Stop();
    }
}
