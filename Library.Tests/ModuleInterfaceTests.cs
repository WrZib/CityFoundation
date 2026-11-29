using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using CityFoundation;
using CityFoundation.Rendering;
using CityFoundation.ViewModels;
using CityFoundation.ViewModels.Personnel;
using CityFoundation.ViewModels.Textile;
using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Textile;
using Xunit;

namespace Library.Tests;

[Collection("WPF XAML resources")]
public class ModuleInterfaceTests
{
    [Fact]
    public void ExistingToolbarIncludesBothModulesAndPreservesOrdinaryTools()
    {
        OnSta(() =>
        {
            var t = new TestTextile();
            var window = new MainWindow(t.World);
            ((MainViewModel)window.DataContext).Attach(t.World);
            var root = Layout(window, 1280, 800);
            Button Category(string tag) => Visuals<Button>(root).Single(b => Equals(b.Tag, tag));
            Category("Population").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout(window, 1280, 800);
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Content, "Кадровая политика"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "POP_Settle"));
            Category("Industry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout(window, 1280, 800);
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Content, "Построить текстильную фабрику"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Content, "Текстильные предприятия"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "BUILD_Workplace"));
            Assert.Contains(Visuals<Button>(root), b => Equals(b.Tag, "BUILD_Erase"));
            window.Content = null;
        });
    }

    [Fact]
    public void PersonnelBindingsSupportRealCommandsAndRejectBusyEdits()
    {
        OnSta(() =>
        {
            var t = new TestTextile();
            var id = t.Id;
            var city = new MainViewModel();
            city.Attach(t.World);
            var org = Assert.Single(t.World.City.Personnel.Organizations);
            var model = new PersonnelViewModel(city, org.Id);
            var window = new PersonnelWindow(null, model);
            var root = Layout(window, 1040, 690);
            var organizationLabel = Visuals<TextBlock>(root).Single(text => text.Text.StartsWith("Организация · "));
            Assert.Equal(Color.FromRgb(230, 234, 240), Assert.IsType<SolidColorBrush>(organizationLabel.Foreground).Color);
            var name = Assert.Single(Visuals<TextBox>(root));
            name.Text = "Текстильное объединение";
            name.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            var create = ButtonFor(root, "Association");

            city.IsBusy = true;
            Assert.False(create.IsEnabled);
            Fire(create);
            Assert.Empty(t.World.City.Personnel.Associations);
            city.IsBusy = false;
            Fire(create);
            Assert.Equal("Текстильное объединение", Assert.Single(t.World.City.Personnel.Associations).Name);

            var tabs = Assert.Single(Visuals<TabControl>(root));
            tabs.SelectedIndex = 1;
            Layout(window, 1040, 690);
            var snapshot = new PersonnelService().Describe(t.World, org.Id);
            var seat = snapshot.Seats.First(s => s.Job.Role == JobRole.Spinner);
            Visuals<DataGrid>(root).Single(grid => ReferenceEquals(grid.ItemsSource, model.Seats)).SelectedValue = seat.Position.Id;
            Visuals<DataGrid>(root).Single(grid => ReferenceEquals(grid.ItemsSource, model.Candidates)).SelectedValue = t.City.Father.Id;
            Fire(ButtonFor(root, "Hire"));
            Assert.Equal(id, t.City.Father.Employment!.WorkplaceId);
            Assert.Equal(EmploymentSource.Manual, t.City.Father.Employment.Source);
            PopulationSystem.AssignActivities(t.World);
            Assert.Equal(seat.Position.Id, t.City.Father.Employment.StaffPositionId);
            Capture(root, 1040, 690, "module-personnel.png");
            window.Close();
        });
    }

    [Fact]
    public void FactoryWindowsBindFormsAndCommandsAndRespectDeletionAndWorldReplacement()
    {
        OnSta(() =>
        {
            var t = new TestTextile();
            var factoryId = t.Id;
            var city = new MainViewModel();
            city.Attach(t.World);
            bool shown = false, focused = false, staff = false;
            var list = new TextileFactoryListViewModel(city, id => shown = id == factoryId, id => focused = id == factoryId, _ => staff = true);
            var listWindow = new TextileFactoryListWindow(null, list);
            var listRoot = Layout(listWindow, 815, 440);
            Assert.Single(list.Factories);
            Assert.True(Visuals<DataGrid>(listRoot).Single().Columns[0].ActualWidth >= 140);
            foreach (var button in Visuals<Button>(listRoot).Where(b => b.Command != null)) Fire(button);
            Assert.True(shown && focused && staff);
            Capture(listRoot, 815, 440, "module-factories.png");

            var card = new TextileFactoryCardViewModel(city, t.Id, _ => { });
            var cardWindow = new TextileFactoryCardWindow(null, card);
            var cardRoot = Layout(cardWindow, 1010, 680);
            var tabs = Assert.Single(Visuals<TabControl>(cardRoot));
            Capture(cardRoot, 1010, 680, "module-workshops.png");
            tabs.SelectedIndex = 1;
            Layout(cardWindow, 1010, 680);
            var text = Assert.Single(Visuals<TextBox>(cardRoot));
            text.Text = "-4";
            var supply = ButtonFor(cardRoot, "Supply");
            Fire(supply);
            Assert.Contains("положительное", card.Notice);
            Assert.Empty(t.Factory.Warehouse.Lots);
            text.Text = "6";
            Fire(supply);
            Assert.Equal(6, t.Available(MaterialKind.Cotton));

            tabs.SelectedIndex = 2;
            Layout(cardWindow, 1010, 680);
            Fire(ButtonFor(cardRoot, "Create"));
            Assert.Single(card.Orders);
            Fire(ButtonFor(cardRoot, "Start"));
            Assert.Equal(OrderStatus.Queued, Assert.Single(card.Orders).Status);
            city.IsBusy = true;
            Assert.False(ButtonFor(cardRoot, "Pause").IsEnabled);
            Fire(ButtonFor(cardRoot, "Pause"));
            Assert.Equal(OrderStatus.Queued, Assert.Single(t.Factory.Orders).Status);
            city.IsBusy = false;
            Capture(cardRoot, 1010, 680, "module-orders.png");

            var factoryCell = t.World.City.Buildings.Single(b => b.Id == t.Id).Cell;
            city.RemoveBuilding(factoryCell);
            card.Refresh(true);
            list.Refresh(true);
            Assert.False(card.IsEditable);
            Assert.Contains("снесена", card.Summary);
            Assert.Empty(list.Factories);

            bool cardClosed = false, listClosed = false;
            cardWindow.Closed += (_, _) => cardClosed = true;
            listWindow.Closed += (_, _) => listClosed = true;
            city.Attach(new World());
            Assert.True(cardClosed);
            Assert.True(listClosed);
        });
    }

    [Fact]
    public void FailedLoadDoesNotExpireModuleWindow()
    {
        OnSta(() =>
        {
            var t = new TestTextile();
            var city = new MainViewModel();
            city.Attach(t.World);
            var model = new TextileFactoryCardViewModel(city, t.Id, _ => { });
            var window = new TextileFactoryCardWindow(null, model);
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            string path = Path.Combine(Path.GetTempPath(), $"Invalid-City-{Guid.NewGuid():N}.sav");
            File.WriteAllBytes(path, [1, 2, 3]);
            try
            {
                city.IsBusy = true;
                var load = city.LoadAsync(path);
                Assert.Throws<InvalidDataException>(() => Complete(load));
                city.IsBusy = false;
                Assert.False(closed);
                Assert.Same(t.World, city.World);
                Assert.True(model.IsEditable);
            }
            finally { File.Delete(path); window.Close(); }
        });
    }

    [Fact]
    public void OnlyNewCompletionsArePublishedToTheNotificationCenter()
    {
        var test = new TestTextile();
        test.Hire(test.City.Father, JobRole.Spinner);
        test.SetAtWork(test.City.Father);
        test.Supply(MaterialKind.Cotton, 2);
        test.Queue("cotton-yarn", 1);
        var vm = new MainViewModel();
        vm.Attach(test.World);
        vm.Advance(TimeSpan.FromSeconds(2));
        Assert.DoesNotContain(vm.Notifications.History, item => item.Title == "Текстильное производство");
        vm.Advance(TimeSpan.FromSeconds(1));
        var notice = Assert.Single(vm.Notifications.History, item => item.Title == "Текстильное производство");
        Assert.Contains("1", notice.Message);
        vm.Attach(test.World);
        vm.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(vm.Notifications.History, item => item.Title == "Текстильное производство");
        Assert.Equal(1, notice.RepeatCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MapSelectionFindsFactoryAndHouseInEachRendererAndHonorsGroundTool(bool mesh)
    {
        OnSta(() =>
        {
            var city = new TestCity();
            var factory = new TextileFactoryService().Place(city.World, new(15, 9));
            var building = city.World.City.Buildings.Single(b => b.Id == factory.BuildingId);
            var viewport = new Canvas { Width = 1050, Height = 740 };
            var content = new Canvas(); viewport.Children.Add(content);
            viewport.Measure(new Size(1050, 740)); viewport.Arrange(new Rect(0, 0, 1050, 740));
            using var renderer = new WorldMapRenderer(viewport, content, useTerrainMesh: mesh);
            Complete(renderer.SetWorldAsync(city.World));
            renderer.FocusPosition(new(13.5, 10.5), 18);
            Complete(renderer.WaitForTerrainAsync());
            renderer.RefreshCity(null, null);
            var ids = new List<Guid>();
            renderer.BuildingSelected += ids.Add;
            var point = Project(building.Cell);
            Assert.True(renderer.TrySelectBuildingCard(point));
            Assert.True(renderer.TrySelectBuildingCard(point, cycle: true));
            Assert.True(renderer.TrySelectBuildingCard(Project(city.Home.Cell)));
            renderer.SetMapTool(_ => { }, groundPlacement: true);
            Assert.False(renderer.TrySelectBuildingCard(point));
            Assert.Equal(building.Cell, renderer.PickMapActionCell(Project(building.Cell, true)));
            Assert.Equal(new[] { building.Id, building.Id, city.Home.Id }, ids);

            Point Project(RoadCell cell, bool ground = false)
            {
                var position = MapPosition.Center(cell);
                return renderer.MeshScene is { } scene
                    ? scene.Project(new Point3D(position.X, scene.SurfaceHeight(position.X, position.Y) + (ground ? 0 : .15), position.Y))
                    : renderer.GroundToView(new Point(position.X * 2.5, position.Y * 2.5 - (ground ? 0 : .2)));
            }
        });
    }

    private static FrameworkElement Layout(Window window, int width, int height)
    {
        var root = (FrameworkElement)window.Content;
        Arrange(root, width, height);
        return root;
    }

    private static void Arrange(FrameworkElement root, int width, int height)
    {
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        foreach (var grid in Visuals<DataGrid>(root)) grid.InvalidateMeasure();
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
    }

    private static Button ButtonFor(DependencyObject root, string operation) =>
        Visuals<Button>(root).Single(b => Equals(b.CommandParameter, operation));

    private static void Fire(Button button) => button.Command?.Execute(button.CommandParameter);

    private static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Visuals<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void Capture(FrameworkElement root, int width, int height, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("CITY_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Arrange(root, width, height);
        var pixels = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        pixels.Render(root);
        Directory.CreateDirectory(directory);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(pixels));
        using var file = File.Create(Path.Combine(directory, name));
        png.Save(file);
    }

    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Module layout thread timed out.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void Complete(Task task)
    {
        var frame = new DispatcherFrame();
        var dispatcher = Dispatcher.CurrentDispatcher;
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timeout.Tick += (_, _) => frame.Continue = false;
        timeout.Start();
        _ = task.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)), TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        timeout.Stop();
        Assert.True(task.IsCompleted, "Module map rendering timed out.");
        task.GetAwaiter().GetResult();
    }
}
