using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CityFoundation;
using CityFoundation.Rendering;
using CityFoundation.ViewModels;
using CityFoundation.Controls;
using Xunit;

namespace Library.Tests;

// The WPF pack resource stream cache is shared across STA threads.
[Collection("WPF XAML resources")]
public class InterfaceRenderingTests
{
    [Theory]
    [InlineData(1280, 800)] [InlineData(1024, 640)]
    public void LayoutAndBindingsRenderOffscreenWithoutOpeningWindows(int width, int height)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var city = new TestCity(8); city.Engine().AdvanceGameTime(TimeSpan.FromSeconds(5));
                var window = new MainWindow(city.World);
                var vm = (MainViewModel)window.DataContext; vm.Attach(city.World);
                vm.SelectedResident = vm.Residents.First(r => r.Id == city.Father.Id);
                var root = (FrameworkElement)window.Content;
                root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
                var viewport = (Canvas)window.FindName("MapViewport"); var content = (Canvas)window.FindName("MapContent");
                using var renderer = new WorldMapRenderer(viewport, content) { ViewportInsets = new Thickness(350, 80, 210, 135) };
                var task = renderer.SetWorldAsync(city.World);
                var frame = new DispatcherFrame(); var dispatcher = Dispatcher.CurrentDispatcher;
                var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
                timeout.Tick += (_, _) => frame.Continue = false; timeout.Start();
                task.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)));
                Dispatcher.PushFrame(frame); timeout.Stop();
                Assert.True(task.IsCompleted, "Offscreen map rendering timed out."); task.GetAwaiter().GetResult();
                renderer.FocusCity(); renderer.RefreshCity(vm.SelectedResidentId, vm.PreviewRoute);
                dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                root.UpdateLayout();
                var incidentsButton = Buttons(root).Single(button => Equals(button.Tag, "Incidents"));
                Assert.Null(incidentsButton.ContentTemplate);
                var submenu = (WrapPanel)window.FindName("SubMenuPanel");
                var submenuTitle = (TextBlock)window.FindName("SubMenuTitle");
                var submenuBorder = (Border)window.FindName("SubMenuBorder");
                (string Category, string Scenario)[] incidentMenu =
                [
                    ("Стихийное бедствие", "Торнадо"),
                    ("Авария", "Упавшее дерево на дороге"),
                    ("Поломка", "Поломка машины"),
                    ("Происшествие", "Свалка")
                ];
                incidentsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Visible, submenuBorder.Visibility);
                foreach (var (category, scenario) in incidentMenu)
                {
                    Assert.Equal("Инциденты", submenuTitle.Text);
                    Assert.Equal(incidentMenu.Select(item => item.Category).Append("Управление").Append("Случайные события"), submenu.Children.OfType<Button>().Select(button => button.Content));
                    Assert.All(submenu.Children.OfType<Button>(), button => Assert.IsAssignableFrom<Geometry>(button.Tag));
                    var categoryButton = submenu.Children.OfType<Button>().Single(button => Equals(button.Content, category));
                    categoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(category, submenuTitle.Text);
                    Assert.Equal(new[] { "Назад", scenario }, submenu.Children.OfType<Button>().Select(button => button.Content));
                    Assert.All(submenu.Children.OfType<Button>(), button => Assert.NotNull(button.ContentTemplate));
                    var backButton = submenu.Children.OfType<Button>().Single(button => Equals(button.Content, "Назад"));
                    backButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                incidentsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Visibility.Collapsed, submenuBorder.Visibility);

                var roadsButton = Buttons(root).Single(button => button.Tag is string tag && tag == "Roads");
                roadsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                root.UpdateLayout();
                Assert.Equal("4", ((TextBlock)window.FindName("PopulationText")).Text);
                Assert.Equal(vm.GameDate, ((TextBlock)window.FindName("GameDateText")).Text);
                Assert.NotNull(((Button)window.FindName("PauseButton")).Command);
                var panel = (FrameworkElement)window.FindName("ResidentsPanel");
                var toolbar = (FrameworkElement)window.FindName("GameToolbar");
                Rect panelBounds = panel.TransformToAncestor(root).TransformBounds(new Rect(panel.RenderSize));
                Rect toolbarBounds = toolbar.TransformToAncestor(root).TransformBounds(new Rect(toolbar.RenderSize));
                Assert.True(panelBounds.Bottom <= toolbarBounds.Top, $"Resident panel overlaps toolbar at {width}x{height}.");
                Assert.True(toolbarBounds.Width <= width && toolbarBounds.Left >= 0, "Expanded road tools overflow the window.");
                vm.ReportFailure("Строительство дороги", "Слишком близко к параллельной дороге. Между улицами нужно оставить два пустых ряда клеток. Жёлтый ряд предназначен для зданий.");
                vm.ReportFailure("Заселение семьи", "Выберите жилой дом. Для семьи нужно четыре свободных места.");
                dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); root.UpdateLayout();
                var notices = (NotificationHost)window.FindName("Notices");
                Assert.Same(vm.Notifications, notices.Center);
                Assert.Contains(Texts(notices), text => text.Text.Contains("два пустых ряда"));
                Assert.Contains(Texts(notices), text => text.Text.Contains("четыре свободных места"));
                Assert.Contains(Buttons(notices), b => Equals(b.Content, "Копировать"));
                Rect noticeBounds = notices.TransformToAncestor(root).TransformBounds(new Rect(notices.RenderSize));
                Assert.True(noticeBounds.Width > 200 && noticeBounds.Right <= width && noticeBounds.Bottom <= height,
                    $"Notifications overflow {width}x{height}: {noticeBounds}.");
                vm.Notifications.IsHistoryOpen = true;
                dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); root.UpdateLayout();
                Assert.Contains(Texts(notices), text => text.Text == "История уведомлений" && text.ActualHeight > 0);
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root);
                string? previewDirectory = Environment.GetEnvironmentVariable("CITY_PREVIEW_DIR");
                if (!string.IsNullOrEmpty(previewDirectory))
                {
                    Directory.CreateDirectory(previewDirectory);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Create(Path.Combine(previewDirectory, $"city-{width}x{height}.png")); encoder.Save(file);
                }
                window.Content = null;
            }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Offscreen layout thread timed out.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static IEnumerable<Button> Buttons(DependencyObject root)
    {
        if (root is Button button) yield return button;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Buttons(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private static IEnumerable<TextBlock> Texts(DependencyObject root)
    {
        if (root is TextBlock text) yield return text;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Texts(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
