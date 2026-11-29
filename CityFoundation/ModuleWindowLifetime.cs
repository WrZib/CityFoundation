using System.Windows;
using System.Windows.Threading;
using CityFoundation.ViewModels;

namespace CityFoundation;

internal static class ModuleWindowLifetime
{
    internal static void Watch(Window window, ModuleViewModel model)
    {
        var refresh = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher) { Interval = TimeSpan.FromMilliseconds(750) };
        refresh.Tick += (_, _) => { if (window.IsVisible) model.Refresh(); };
        void CloseWithWorld() => window.Close();
        model.WorldReplaced += CloseWithWorld;
        window.Loaded += (_, _) => refresh.Start();
        window.Activated += (_, _) => model.Refresh(true);
        window.Closed += (_, _) =>
        {
            refresh.Stop();
            model.WorldReplaced -= CloseWithWorld;
            model.Dispose();
        };
    }
}
