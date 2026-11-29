using System.Windows;
using CityFoundation.ViewModels.Personnel;

namespace CityFoundation;

public partial class PersonnelWindow : Window
{
    public PersonnelWindow(Window? owner, PersonnelViewModel model)
    {
        InitializeComponent();
        if (owner != null) Owner = owner;
        DataContext = model;
        ModuleWindowLifetime.Watch(this, model);
    }

    private void SelectStructure(object sender, RoutedPropertyChangedEventArgs<object> args) =>
        (DataContext as PersonnelViewModel)?.SelectNode(args.NewValue as StructureNode);
}
