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
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace CityFoundation
{
    /// <summary>
    /// Логика взаимодействия для MedicalFacilityListWindow.xaml
    /// </summary>
    public partial class MedicalFacilityListWindow : Window
    {
        public MedicalFacilityListWindow(Window owner, CityFoundation.ViewModels.Healthcare.MedicalFacilityListViewModel vm)
        {
            InitializeComponent();
            Owner = owner;
            DataContext = vm;
        }
    }
}
