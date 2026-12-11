using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using CityFoundation.ViewModels;

namespace CityFoundation;

/// <summary>
/// Окно для просмотра списка жилых домов в городе.
/// Позволяет выбрать дом, открыть его карточку, найти на карте или обновить список.
/// </summary>
public sealed class HousingBrowserWindow : Window
{
    /// <summary>
    /// Инициализирует новое окно просмотра жилых домов.
    /// </summary>
    public HousingBrowserWindow(Window owner, HousingBrowserViewModel model)
    {
        // Настройка базовых свойств окна и привязка контекста данных (ViewModel)
        Owner = owner; DataContext = model; Title = "Жилые дома";
        Width = 720; Height = 470; MinWidth = 520; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // Создание корневой панели с отступами
        var panel = new DockPanel { Margin = new Thickness(14) };

        // Текстовая подсказка для пользователя (прикреплена к верхнему краю)
        var hint = new TextBlock { Text = "Выберите дом в списке, чтобы открыть его карточку или найти на карте.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint);

        // Панель для кнопок управления (прикреплена к нижнему краю)
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };

        // Динамическое создание кнопок. Кортеж содержит: Текст на кнопке, Имя свойства-команды во ViewModel
        foreach (var item in new[] { ("Карточка дома", nameof(model.OpenCommand)), ("Найти на карте", nameof(model.FocusCommand)), ("Обновить", nameof(model.RefreshCommand)) })
        {
            var button = new Button { Content = item.Item1, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 8, 0) };
            // Привязка кнопки к соответствующей команде (Command) в ViewModel
            button.SetBinding(Button.CommandProperty, item.Item2); buttons.Children.Add(button);
        }
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);

        // Создание таблицы (DataGrid) для отображения списка домов
        var table = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            CanUserAddRows = false
        };

        // Динамическое добавление колонок. Кортеж содержит: Заголовок колонки, Имя свойства в строке таблицы
        foreach (var column in new[] { ("Дом", nameof(HousingBrowserRow.Name)), ("Этажи", nameof(HousingBrowserRow.Floors)),
            ("Жители", nameof(HousingBrowserRow.Population)), ("Износ", nameof(HousingBrowserRow.Wear)), ("Клетка", nameof(HousingBrowserRow.Cell)) })
            table.Columns.Add(new DataGridTextColumn { Header = column.Item1, Binding = new Binding(column.Item2), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

        // Привязка источника данных таблицы к коллекции домов во ViewModel
        table.SetBinding(ItemsControl.ItemsSourceProperty, nameof(model.Homes));

        // Двусторонняя привязка: выделенная в таблице строка синхронизируется со свойством Selected во ViewModel
        table.SetBinding(DataGrid.SelectedItemProperty, new Binding(nameof(model.Selected)) { Mode = BindingMode.TwoWay });

        // Обработка двойного клика по строке таблицы для открытия карточки дома
        table.MouseDoubleClick += (_, e) =>
        {
            // Проверяем, что клик был именно по строке (DataGridRow), а не по заголовку или пустому месту, и что команда доступна
            if (ItemsControl.ContainerFromElement(table, e.OriginalSource as DependencyObject) is DataGridRow && model.OpenCommand.CanExecute(null))
                model.OpenCommand.Execute(null);
        };

        // Добавляем таблицу на панель и делаем панель содержимым окна
        panel.Children.Add(table); Content = panel;

        // Обновление списка домов каждый раз, когда окно получает фокус (становится активным)
        Activated += (_, _) => model.Refresh();
    }
}
