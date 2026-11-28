using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CityFoundation;

public partial class App : Application
{
    public App()
    {
        // Let WPF use the GPU. The explicit fallback is available for incompatible graphics drivers.
        if (Environment.GetEnvironmentVariable("CITYFOUNDATION_SOFTWARE_RENDERING") == "1")
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
    }
}
