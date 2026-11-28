using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CityFoundation;

public partial class App : Application
{
    public App()
    {
        // Use software rendering before the first WPF window is created.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
    }
}
