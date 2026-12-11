using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CityFoundation.ViewModels;

namespace CityFoundation;

/// <summary>
/// Окно карточки жилого дома. Отображает подробную информацию о здании, 
/// позволяет заселить семью или запустить ремонт, а также автоматически обновляет данные.
/// </summary>
public sealed class HousingCardWindow : Window
{
    /// <summary>
    /// Инициализирует новое окно карточки дома.
    /// </summary>
    public HousingCardWindow(Window owner, HousingCardViewModel model)
    {
        // Настройка базовых свойств окна и привязка контекста данных (ViewModel)
        Owner = owner; DataContext = model; Title = "Жилой дом"; Width = 370; Height = 560;

        // Позиционируем окно вручную (справа от главного окна игры)
        WindowStartupLocation = WindowStartupLocation.Manual;
        // Вычисляем отступ слева, чтобы карточка прилипала к правому краю окна-владельца с отступом в 20 пикселей
        Left = owner.Left + Math.Max(0, owner.ActualWidth - Width - 20);
        Top = owner.Top + 65;

        // Окно не должно забирать фокус на себя при открытии, чтобы не прерывать игру
        ShowActivated = false;

        // Создание основной вертикальной панели с отступами
        var panel = new StackPanel { Margin = new Thickness(18) };

        // Блок с текстовой информацией о доме (детали заселения, состояние и т.д.)
        var details = new TextBlock { TextWrapping = TextWrapping.Wrap };
        details.SetBinding(TextBlock.TextProperty, nameof(model.Details)); panel.Children.Add(details);

        // Кнопка заселения новой семьи
        var settle = new Button { Content = "Заселить семью", Margin = new Thickness(0, 14, 0, 6), Padding = new Thickness(8) };
        settle.SetBinding(Button.CommandProperty, nameof(model.SettleCommand)); panel.Children.Add(settle);

        // Кнопка ремонта, которая снижает износ здания на 25%
        var repair = new Button { Content = "Ремонт · снизить износ на 25%", Padding = new Thickness(8) };
        repair.SetBinding(Button.CommandProperty, nameof(model.RepairCommand)); panel.Children.Add(repair);

        // Оборачиваем панель в ScrollViewer на случай, если контент не поместится по высоте
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        // Создаем таймер для автоматического обновления данных (раз в секунду), 
        // чтобы показатели износа и населения всегда были актуальными
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => model.Refresh(); timer.Start();

        // Важно остановить таймер при закрытии окна, чтобы избежать утечек памяти
        Closed += (_, _) => timer.Stop();
    }
}