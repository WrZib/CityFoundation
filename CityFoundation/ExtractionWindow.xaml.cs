using System.Windows;
using CityFoundation.ViewModels;
using Library.Mining;

namespace CityFoundation;

public partial class ExtractionWindow : Window
{
    public ExtractionWindow(ResourceExtractionSystem system)
    {
        InitializeComponent();
        DataContext = new ExtractionViewModel(system);
    }
}