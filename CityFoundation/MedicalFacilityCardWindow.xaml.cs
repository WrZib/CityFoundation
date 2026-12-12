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
    /// Логика взаимодействия для MedicalFacilityCardWindow.xaml
    /// </summary>
    public partial class MedicalFacilityCardWindow : Window
    {
        public MedicalFacilityCardWindow(Window owner, CityFoundation.ViewModels.Healthcare.MedicalFacilityCardViewModel vm)
        {
            InitializeComponent();
            Owner = owner;
            DataContext = vm;
        }
    }
}
