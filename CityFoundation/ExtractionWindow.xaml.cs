using System.Windows;
using CityFoundation.ViewModels.Mining;
using Library.Mining;
using Library.Models;

namespace CityFoundation;

public partial class ExtractionWindow : Window
{
    public ExtractionWindow(ResourceExtractionSystem system, World world)
    {
        InitializeComponent();
        DataContext = new ExtractionViewModel(system, world);
    }
}
