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
    /// Логика взаимодействия для EducationFacilityCardWindow.xaml
    /// </summary>
    public partial class EducationFacilityCardWindow : Window
    {
        public EducationFacilityCardWindow(Window owner, CityFoundation.ViewModels.Education.EducationFacilityCardViewModel vm)
        {
            InitializeComponent();
            Owner = owner;
            DataContext = vm;
        }
    }
}
