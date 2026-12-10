using System.Windows;
using CityFoundation.ViewModels;
using Library.Pedestrian;
using CityFoundation.ViewModels.Pedestrian;

namespace CityFoundation;

public partial class PedestrianWindow : Window
{
    public PedestrianWindow(PedestrianNetwork network)
    {
        InitializeComponent();
        DataContext = new PedestrianViewModel(network);
    }
}