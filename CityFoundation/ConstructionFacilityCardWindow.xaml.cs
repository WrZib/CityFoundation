using System.Windows;
using System.Windows.Threading;
using Library.ConstructionIndustry;
using Library.Models;

namespace CityFoundation;

//карточка предприятия строительной промышленности
public partial class ConstructionFacilityCardWindow : Window
{
    private readonly ViewModels.MainViewModel viewModel;
    private readonly World world;
    private readonly Guid buildingId;
    private readonly DispatcherTimer timer;

    public ConstructionFacilityCardWindow(Window owner, ViewModels.MainViewModel viewModel, Guid buildingId)
    {
        InitializeComponent();
        Owner = owner;
        this.viewModel = viewModel;
        world = viewModel.World!;
        this.buildingId = buildingId;
        RefreshData();
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => RefreshData();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    //показывает актуальные данные предприятия
    private void RefreshData()
    {
        var facility = ConstructionIndustryService.Find(world, buildingId);
        var building = world.City.Buildings.FirstOrDefault(b => b.Id == buildingId);
        if (facility == null || building == null)
        {
            NameText.Text = "Предприятие снесено";
            TypeText.Text = "";
            ToggleButton.IsEnabled = false;
            return;
        }

        var state = world.City.ConstructionIndustry;
        int required = ConstructionCatalog.RequiredStaff(facility.Type);
        int workers = world.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == buildingId);
        double efficiency = 0.5 + 0.5 * Math.Min(1.0, workers / (double)required);

        NameText.Text = building.Name;
        TypeText.Text = ConstructionCatalog.TypeTitle(facility.Type);
        WorkersText.Text = $"Сотрудники: {workers} из {required} (эффективность {efficiency * 100:F0}%)";

        var recipe = ConstructionCatalog.RecipeFor(facility.Type);
        if (recipe != null)
        {
            string output = $"{ConstructionCatalog.MaterialTitle(recipe.Output)} {recipe.OutputPerHour * efficiency:F2} " +
                $"{ConstructionCatalog.Unit(recipe.Output)}/ч";
            string inputs = recipe.InputsPerHour.Count == 0 ? "сырьё не требуется" : "нужно: " + string.Join(", ",
                recipe.InputsPerHour.Select(p => $"{ConstructionCatalog.MaterialTitle(p.Key)} {p.Value * efficiency:F2} {ConstructionCatalog.Unit(p.Key)}/ч"));
            ProductionText.Text = $"Выпуск: {output} ({inputs})";
            ProducedText.Text = $"Всего выпущено: {facility.ProducedTotal:F1}";
        }
        else
        {
            int active = state.Projects.Count(p => p.Status == ConstructionProjectStatus.InProgress);
            ProductionText.Text = $"Выполняет строительные проекты: в работе {active}, всего сдано {state.ProjectsCompleted}.";
            ProducedText.Text = "Строительная организация переводит материалы в готовые объекты.";
        }

        StatusText.Text = facility.Enabled ? "Состояние: работает" : "Состояние: остановлено";
        ToggleButton.Content = facility.Enabled ? "Остановить" : "Запустить";
        ToggleButton.IsEnabled = true;
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        var facility = ConstructionIndustryService.Find(world, buildingId);
        if (facility == null) return;
        viewModel.SetConstructionFacilityEnabled(buildingId, !facility.Enabled);
        RefreshData();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
