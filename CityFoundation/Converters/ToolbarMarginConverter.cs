using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CityFoundation.Converters;

public sealed class ToolbarMarginConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        new Thickness(15, 50, 0, Math.Max(135, (value is double height ? height : 0) + 30));
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
