using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using CityFoundation.ViewModels;

namespace CityFoundation;

public sealed class HousingBrowserWindow : Window
{
    public HousingBrowserWindow(Window owner, HousingBrowserViewModel model)
    {
        Owner = owner; DataContext = model; Title = "Жилые дома";
        Width = 720; Height = 470; MinWidth = 520; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(14) };
        var hint = new TextBlock { Text = "Выберите дом в списке, чтобы открыть его карточку или найти на карте.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var item in new[] { ("Карточка дома", nameof(model.OpenCommand)), ("Найти на карте", nameof(model.FocusCommand)), ("Обновить", nameof(model.RefreshCommand)) })
        {
            var button = new Button { Content = item.Item1, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 8, 0) };
            button.SetBinding(Button.CommandProperty, item.Item2); buttons.Children.Add(button);
        }
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var table = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow, CanUserAddRows = false };
        foreach (var column in new[] { ("Дом", nameof(HousingBrowserRow.Name)), ("Этажи", nameof(HousingBrowserRow.Floors)),
            ("Жители", nameof(HousingBrowserRow.Population)), ("Износ", nameof(HousingBrowserRow.Wear)), ("Клетка", nameof(HousingBrowserRow.Cell)) })
            table.Columns.Add(new DataGridTextColumn { Header = column.Item1, Binding = new Binding(column.Item2), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        table.SetBinding(ItemsControl.ItemsSourceProperty, nameof(model.Homes));
        table.SetBinding(DataGrid.SelectedItemProperty, new Binding(nameof(model.Selected)) { Mode = BindingMode.TwoWay });
        table.MouseDoubleClick += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(table, e.OriginalSource as DependencyObject) is DataGridRow && model.OpenCommand.CanExecute(null))
                model.OpenCommand.Execute(null);
        };
        panel.Children.Add(table); Content = panel;
        Activated += (_, _) => model.Refresh();
    }
}
