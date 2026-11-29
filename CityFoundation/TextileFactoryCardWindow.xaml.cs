using System.Windows;
using CityFoundation.ViewModels.Textile;

namespace CityFoundation;

public partial class TextileFactoryCardWindow : Window
{
    public TextileFactoryCardWindow(Window? owner, TextileFactoryCardViewModel model)
    {
        InitializeComponent();
        if (owner != null) Owner = owner;
        DataContext = model;
        ModuleWindowLifetime.Watch(this, model);
    }
}
