using System.Windows;
using CityFoundation.ViewModels.Textile;

namespace CityFoundation;

public partial class TextileFactoryListWindow : Window
{
    public TextileFactoryListWindow(Window? owner, TextileFactoryListViewModel model)
    {
        InitializeComponent();
        if (owner != null) Owner = owner;
        DataContext = model;
        ModuleWindowLifetime.Watch(this, model);
    }
}
