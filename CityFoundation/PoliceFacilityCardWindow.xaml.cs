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
    /// Логика взаимодействия для PoliceFacilityCardWindow.xaml
    /// </summary>
    public partial class PoliceFacilityCardWindow : Window
    {
        public PoliceFacilityCardWindow(Window owner, PoliceFacilityCardViewModel model)
        {
            InitializeComponent();
            Owner = owner;
            DataContext = model;
            ModuleWindowLifetime.Watch(this, model);
        }
    }
}
