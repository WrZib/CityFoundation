using CityFoundation.ViewModels.Mining;
using System.Windows;

namespace CityFoundation;

public partial class ExtractionWindow : Window
{
    public ExtractionWindow()
    {
        InitializeComponent();
        Activated += (_, __) => (DataContext as ExtractionViewModel)?.Refresh();
        Closed += (_, __) => (DataContext as ExtractionViewModel)?.StopTimer();
    }

}
