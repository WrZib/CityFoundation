using CityFoundation.ViewModels.PoliceService;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace CityFoundation
{
    /// <summary>
    /// Логика взаимодействия для PoliceFacilityListWindow.xaml
    /// </summary>
    public partial class PoliceFacilityListWindow : Window
    {
        public PoliceFacilityListWindow(Window owner, PoliceFacilityListViewModel model)
        {
            InitializeComponent();
            Owner = owner;
            DataContext = model;
            ModuleWindowLifetime.Watch(this, model);
        }
    }
}
