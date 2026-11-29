using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CityFoundation.ViewModels;
using Library.Population;

namespace CityFoundation;

public sealed class HousingBuildDialog : Window
{
    public HousingBuildViewModel Model { get; }
    public HousingBuildDialog(Window? owner, HousingType type)
    {
        Owner = owner; Model = new(type); DataContext = Model;
        Title = Model.Title; Width = 390; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Количество этажей", Margin = new Thickness(0, 0, 0, 8) });
        var floors = new ComboBox { ItemsSource = Model.FloorOptions, MinHeight = 30 };
        floors.SetBinding(ComboBox.SelectedItemProperty, new Binding(nameof(Model.Floors)) { Mode = BindingMode.TwoWay });
        panel.Children.Add(floors);
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 16) };
        summary.SetBinding(TextBlock.TextProperty, nameof(Model.Summary)); panel.Children.Add(summary);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Отмена", IsCancel = true, MinWidth = 90, Padding = new Thickness(8) };
        var build = new Button { Content = "Построить", IsDefault = true, MinWidth = 100, Padding = new Thickness(8), Margin = new Thickness(8, 0, 0, 0) };
        build.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(cancel); buttons.Children.Add(build); panel.Children.Add(buttons);
        Content = panel;
    }
}
