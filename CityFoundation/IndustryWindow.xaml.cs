using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Library.Industry;
using Library.Models;
using Library.Population;

namespace CityFoundation;

public partial class IndustryWindow : Window
{
    private readonly Library.Models.World world;
    private readonly Action<ResourceType, MaterialType> placeProcessor;
    private readonly Action<PowerSource, double> placePowerPlant;
    private readonly Action<Guid> openFacility;
    private readonly DispatcherTimer timer;
    private readonly IndustryService service = new();

    private static readonly (string Label, ResourceType Resource, MaterialType Output)[] ResourceOptions =
    [
        ("Камень", ResourceType.Stone, MaterialType.ConstructionAggregate),
        ("Железная руда", ResourceType.Iron, MaterialType.RefinedIron),
        ("Медная руда", ResourceType.Copper, MaterialType.RefinedCopper),
        ("Нефть", ResourceType.Oil, MaterialType.Fuel),
        ("Газ", ResourceType.Gas, MaterialType.Fuel)
    ];

    private static readonly (string Label, PowerSource Source)[] PowerOptions =
    [
        ("Газовая", PowerSource.Gas), ("Нефтяная", PowerSource.Oil), ("Угольная", PowerSource.Coal),
        ("Ветровая", PowerSource.Wind), ("Солнечная", PowerSource.Solar), ("Гидроэлектростанция", PowerSource.Hydro)
    ];

    public IndustryWindow(Window owner, Library.Models.World world, Action<ResourceType, MaterialType> placeProcessor,
        Action<PowerSource, double> placePowerPlant, Action<Guid> openFacility)
    {
        InitializeComponent();
        Owner = owner;
        this.world = world;
        this.placeProcessor = placeProcessor;
        this.placePowerPlant = placePowerPlant;
        this.openFacility = openFacility;
        ResourceChoice.ItemsSource = ResourceOptions.Select(x => x.Label).ToArray();
        ResourceChoice.SelectedIndex = 0;
        ResourceChoice.SelectionChanged += (_, _) => UpdateOutputPreview();
        UpdateOutputPreview();
        PowerSourceChoice.ItemsSource = PowerOptions.Select(x => x.Label).ToArray();
        PowerSourceChoice.SelectedIndex = 0;
        RefreshData();
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => RefreshData();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    private void UpdateOutputPreview()
    {
        if (OutputPreview != null && ResourceChoice.SelectedIndex >= 0 && ResourceChoice.SelectedIndex < ResourceOptions.Length)
            OutputPreview.Text = "→ " + MaterialName(ResourceOptions[ResourceChoice.SelectedIndex].Output);
    }

    private void CreateProcessor_Click(object sender, RoutedEventArgs e)
    {
        if (ResourceChoice.SelectedIndex < 0) { MessageText.Text = "Выберите перерабатываемый ресурс."; return; }
        var option = ResourceOptions[ResourceChoice.SelectedIndex];
        placeProcessor(option.Resource, option.Output);
        MessageText.Text = "Режим размещения включён. Щёлкните по свободной клетке рядом с дорогой.";
    }

    private void CreatePowerPlant_Click(object sender, RoutedEventArgs e)
    {
        if (PowerSourceChoice.SelectedIndex < 0) { MessageText.Text = "Выберите тип электростанции."; return; }
        if (!double.TryParse(PowerCapacity.Text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var capacity) || capacity <= 0)
        { MessageText.Text = "Мощность должна быть положительным числом (например, 10)."; return; }
        placePowerPlant(PowerOptions[PowerSourceChoice.SelectedIndex].Source, capacity);
        MessageText.Text = "Режим размещения включён. Щёлкните по свободной клетке рядом с дорогой.";
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshData();

    private void RefreshData()
    {
        var state = world.City.Industry;
        var rows = new List<FacilityRow>();
        foreach (var processor in state.Processors)
        {
            var building = world.City.Buildings.FirstOrDefault(b => b.Id == processor.BuildingId);
            rows.Add(new(processor.BuildingId, building?.Name ?? "Здание удалено", "Переработка",
                $"{ResourceName(processor.Resource)} → {MaterialName(processor.Output)}",
                $"{processor.ExtractionPerMinute:F1} ед./мин.", processor.Enabled ? "Работает" : "Отключено"));
        }
        foreach (var plant in state.PowerPlants)
        {
            var building = world.City.Buildings.FirstOrDefault(b => b.Id == plant.BuildingId);
            rows.Add(new(plant.BuildingId, building?.Name ?? "Здание удалено", "Электроэнергия",
                PowerName(plant.Source), $"{plant.CapacityPerMinute:F1} ед./мин.",
                plant.Enabled ? "Включена" : "Отключена"));
        }
        FacilitiesGrid.ItemsSource = rows;
        SummaryText.Text = $"Рабочих зданий: {world.City.Buildings.Count(b => b.Kind == BuildingKind.Workplace)} · " +
            $"перерабатывающих цехов: {state.Processors.Count} · электростанций: {state.PowerPlants.Count}";
        MaterialsText.Text = "Запасы материалов: " + (state.Materials.Count == 0 ? "пока нет" :
            string.Join(" · ", state.Materials.OrderBy(x => x.Key).Select(x => $"{MaterialName(x.Key)}: {x.Value:F1}")));
        EnergyText.Text = $"Энергия: выработка {state.ElectricityProduced:F1} ед./мин. · потребление {state.ElectricityConsumed:F1} ед./мин. · " +
            $"дефицит {state.ElectricityDeficit:F1} · накопитель {state.ElectricityStored:F1}";
    }

    private void Focus_Click(object sender, RoutedEventArgs e) => OpenSelectedFacility();

    private void FacilitiesGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenSelectedFacility();

    private void OpenSelectedFacility()
    {
        if (FacilitiesGrid.SelectedItem is not FacilityRow row)
        { MessageText.Text = "Выберите предприятие в таблице."; return; }
        if (!world.City.Buildings.Any(b => b.Id == row.Id)) { MessageText.Text = "Здание больше не существует."; return; }
        openFacility(row.Id);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private static string ResourceName(ResourceType type) => type switch
    {
        ResourceType.Stone => "Камень", ResourceType.Iron => "Железная руда",
        ResourceType.Copper => "Медная руда", ResourceType.Oil => "Нефть",
        ResourceType.Gas => "Газ", _ => type.ToString()
    };
    private static string MaterialName(MaterialType type) => type switch
    {
        MaterialType.ConstructionAggregate => "Строительный заполнитель", MaterialType.RefinedIron => "Железо",
        MaterialType.RefinedCopper => "Медь", MaterialType.Fuel => "Топливо",
        MaterialType.Glass => "Стекло", MaterialType.Stone => "Камень", MaterialType.IronOre => "Железная руда",
        MaterialType.CopperOre => "Медная руда", _ => type.ToString()
    };
    private static string PowerName(PowerSource source) => source switch
    {
        PowerSource.Coal => "Угольная",
        PowerSource.Oil => "Нефтяная",
        PowerSource.Gas => "Газовая",
        PowerSource.Wind => "Ветровая",
        PowerSource.Solar => "Солнечная",
        PowerSource.Hydro => "Гидро",
        _ => source.ToString()
    };
    private sealed record FacilityRow(Guid Id, string Building, string Type, string Details, string Rate, string Status);
}