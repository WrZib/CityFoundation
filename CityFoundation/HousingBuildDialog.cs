using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CityFoundation.ViewModels;
using Library.Population;

namespace CityFoundation;

/// <summary>
/// Диалоговое окно для настройки параметров и подтверждения строительства жилого дома.
/// Позволяет выбрать этажность здания и показывает сводную информацию перед постройкой.
/// </summary>
public sealed class HousingBuildDialog : Window
{
    /// <summary>
    /// Модель представления (ViewModel), содержащая логику и данные для этого окна.
    /// </summary>
    public HousingBuildViewModel Model { get; }

    /// <summary>
    /// Инициализирует новое окно строительства дома.
    /// </summary>
    public HousingBuildDialog(Window? owner, HousingType type)
    {
        // Настройка базовых свойств окна и привязка контекста данных
        Owner = owner; Model = new(type); DataContext = Model;

        // Настройка заголовка, ширины, автоматического подгона высоты под содержимое и запрета на изменение размера
        Title = Model.Title; Width = 390; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // Создание корневой панели с отступами
        var panel = new StackPanel { Margin = new Thickness(20) };

        // Добавление текстовой подписи для выбора этажности
        panel.Children.Add(new TextBlock { Text = "Количество этажей", Margin = new Thickness(0, 0, 0, 8) });

        // Создание выпадающего списка для выбора количества этажей
        var floors = new ComboBox { ItemsSource = Model.FloorOptions, MinHeight = 30 };
        // Двусторонняя привязка выбранного элемента к свойству Floors во ViewModel
        floors.SetBinding(ComboBox.SelectedItemProperty, new Binding(nameof(Model.Floors)) { Mode = BindingMode.TwoWay });
        panel.Children.Add(floors);

        // Блок с итоговой информацией (площадь, вместимость и т.д.), которая автоматически обновляется
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 16) };
        summary.SetBinding(TextBlock.TextProperty, nameof(Model.Summary)); panel.Children.Add(summary);

        // Панель для размещения кнопок управления (выровнена по правому краю)
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

        // Кнопка отмены (закрывает окно, не выполняя действий)
        var cancel = new Button { Content = "Отмена", IsCancel = true, MinWidth = 90, Padding = new Thickness(8) };

        // Кнопка подтверждения строительства
        var build = new Button { Content = "Построить", IsDefault = true, MinWidth = 100, Padding = new Thickness(8), Margin = new Thickness(8, 0, 0, 0) };

        // При клике на "Построить" устанавливаем DialogResult = true, что сигнализирует об успешном завершении диалога
        build.Click += (_, _) => DialogResult = true;

        // Добавляем кнопки на панель, а панель — в корневой контейнер
        buttons.Children.Add(cancel); buttons.Children.Add(build); panel.Children.Add(buttons);

        // Устанавливаем корневую панель в качестве содержимого окна
        Content = panel;
    }
}