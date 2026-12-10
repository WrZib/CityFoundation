using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Library.ConstructionIndustry;
using Library.Models;

namespace CityFoundation;

//окно управления строительной промышленностью города
public partial class ConstructionWindow : Window
{
    private readonly World world;
    private readonly Action<ConstructionFacilityType> placeFacility;
    private readonly Action<ConstructionProjectType> createProject;
    private readonly Action<Guid> cancelProject;
    private readonly Action<Guid> openCard;
    private readonly DispatcherTimer timer;

    public ConstructionWindow(Window owner, World world, Action<ConstructionFacilityType> placeFacility,
        Action<ConstructionProjectType> createProject, Action<Guid> cancelProject, Action<Guid> openCard)
    {
        InitializeComponent();
        Owner = owner;
        this.world = world;
        this.placeFacility = placeFacility;
        this.createProject = createProject;
        this.cancelProject = cancelProject;
        this.openCard = openCard;
        RefreshData();
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => RefreshData();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    //обновляет таблицы предприятий и проектов, сводку и склад
    private void RefreshData()
    {
        var state = world.City.ConstructionIndustry;
        FacilitiesGrid.ItemsSource = ConstructionIndustryService.DescribeFacilities(world).Select(f => new FacilityRow(
            f.BuildingId, f.Name, f.TypeTitle, $"{f.Workers} / {ConstructionCatalog.RequiredStaff(f.Type)}",
            $"{f.ProducedTotal:F1}", f.Enabled ? "Работает" : "Остановлено")).ToList();
        ProjectsGrid.ItemsSource = ConstructionIndustryService.DescribeProjects(world).Select(p => new ProjectRow(
            p.Id, p.Name, p.TypeTitle, p.StatusTitle, $"{p.Progress:F0} / {p.RequiredWork:F0}",
            p.MaterialsLabel, $"{p.Reward:N0} ₽")).ToList();
        SummaryText.Text = $"Предприятий: {state.Facilities.Count} · сдано проектов: {state.ProjectsCompleted} · " +
            $"всего выпущено материалов: {state.TotalProduced:F1}";
        MaterialsText.Text = "Склад материалов: " + string.Join(" · ", ConstructionCatalog.Materials.Select(m =>
            $"{m.Title}: {state.Materials.GetValueOrDefault(m.Type):F1} {m.Unit}"));
    }

    private void BuildCement_Click(object sender, RoutedEventArgs e) => StartPlace(ConstructionFacilityType.CementPlant);
    private void BuildConcrete_Click(object sender, RoutedEventArgs e) => StartPlace(ConstructionFacilityType.ConcretePlant);
    private void BuildBrick_Click(object sender, RoutedEventArgs e) => StartPlace(ConstructionFacilityType.BrickFactory);
    private void BuildCompany_Click(object sender, RoutedEventArgs e) => StartPlace(ConstructionFacilityType.ConstructionCompany);

    //передаёт тип предприятия в главное окно для размещения на карте
    private void StartPlace(ConstructionFacilityType type)
    {
        placeFacility(type);
        MessageText.Text = "Режим размещения включён. Щёлкните по свободной клетке рядом с дорогой.";
    }

    private void CreateResidential_Click(object sender, RoutedEventArgs e) => StartProject(ConstructionProjectType.ResidentialHouse);
    private void CreateInfrastructure_Click(object sender, RoutedEventArgs e) => StartProject(ConstructionProjectType.Infrastructure);

    //создаёт проект и сообщает, хватило ли материалов
    private void StartProject(ConstructionProjectType type)
    {
        int before = world.City.ConstructionIndustry.Projects.Count;
        createProject(type);
        RefreshData();
        MessageText.Text = world.City.ConstructionIndustry.Projects.Count > before
            ? $"Проект «{ConstructionCatalog.ProjectTitle(type)}» создан, материалы списаны со склада."
            : "Не удалось начать проект: проверьте запас материалов на складе.";
    }

    //отменяет выбранный в таблице проект
    private void CancelProject_Click(object sender, RoutedEventArgs e)
    {
        if (ProjectsGrid.SelectedItem is not ProjectRow row)
        {
            MessageText.Text = "Выберите проект в таблице.";
            return;
        }
        var project = world.City.ConstructionIndustry.Projects.FirstOrDefault(p => p.Id == row.Id);
        if (project == null || project.Status != ConstructionProjectStatus.InProgress)
        {
            MessageText.Text = "Можно отменить только проект, который ещё находится в работе.";
            RefreshData();
            return;
        }
        cancelProject(row.Id);
        RefreshData();
        MessageText.Text = "Проект отменён.";
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshData();

    private void Focus_Click(object sender, RoutedEventArgs e) => OpenSelected();

    private void FacilitiesGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenSelected();

    //открывает карточку выбранного предприятия
    private void OpenSelected()
    {
        if (FacilitiesGrid.SelectedItem is not FacilityRow row) { MessageText.Text = "Выберите предприятие в таблице."; return; }
        if (ConstructionIndustryService.Find(world, row.Id) == null)
        {
            MessageText.Text = "Предприятие больше не существует.";
            RefreshData();
            return;
        }
        openCard(row.Id);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    //строка таблицы предприятий
    private sealed record FacilityRow(Guid Id, string Building, string Type, string Workers, string Produced, string Status);

    //строка таблицы проектов
    private sealed record ProjectRow(Guid Id, string Name, string Type, string Status, string Progress, string Materials, string Reward);
}
