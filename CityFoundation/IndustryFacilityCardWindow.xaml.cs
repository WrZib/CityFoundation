using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Library.Industry;
using Library.Models;

namespace CityFoundation;

public partial class IndustryFacilityCardWindow : Window
{
    private readonly World world;
    private readonly Guid buildingId;
    private readonly DispatcherTimer timer;

    public IndustryFacilityCardWindow(Window owner, World world, Guid buildingId)
    {
        InitializeComponent();
        Owner = owner;
        this.world = world;
        this.buildingId = buildingId;
        RefreshCard();
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => RefreshCard();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    private void RefreshCard()
    {
        var building = world.City.Buildings.FirstOrDefault(b => b.Id == buildingId);
        if (building == null)
        {
            FacilityName.Text = "Предприятие удалено";
            FacilitySubtitle.Text = "Здание больше не существует в городе.";
            ToggleButton.IsEnabled = false;
            NoticeText.Text = "Карточка доступна только для просмотра.";
            return;
        }

        FacilityName.Text = building.Name;
        if (!NameEditor.IsKeyboardFocusWithin) NameEditor.Text = building.Name;
        FacilitySubtitle.Text = $"Промышленная площадка · {building.Cell}";
        var processor = world.City.Industry.Processors.FirstOrDefault(p => p.BuildingId == buildingId);
        var plant = world.City.Industry.PowerPlants.FirstOrDefault(p => p.BuildingId == buildingId);
        var state = world.City.Industry;

        if (processor != null)
        {
            TypeText.Text = "Предприятие переработки ресурсов";
            TechnologyText.Text = $"{ResourceName(processor.Resource)} → {MaterialName(processor.Output)}";
            if (!ExtractionEditor.IsKeyboardFocusWithin) ExtractionEditor.Text = processor.ExtractionPerMinute.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            if (!YieldEditor.IsKeyboardFocusWithin) YieldEditor.Text = processor.YieldPerResourceUnit.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            CapacityEditor.IsEnabled = false;
            ExtractionEditor.IsEnabled = YieldEditor.IsEnabled = true;
            SettingsHint.Text = "Можно изменить скорость переработки и выход материала.";
            StatusText.Text = processor.Enabled ? "Работает" : "Остановлено";
            RateText.Text = $"{processor.ExtractionPerMinute:F1} ед. сырья/мин.";
            InputText.Text = $"{ResourceName(processor.Resource)} · коэффициент выхода {processor.YieldPerResourceUnit:F2}";
            OutputText.Text = $"{MaterialName(processor.Output)} · накоплено на предприятии {processor.StoredOutput:F1}";
            MetricPrimary.Text = $"Выпуск: {processor.StoredOutput:F1} ед.";
            MetricSecondary.Text = $"Городской запас «{MaterialName(processor.Output)}»: {state.Materials.GetValueOrDefault(processor.Output):F1} ед.";
            var deposits = world.ResourceDeposits.Where(d => d.Type == processor.Resource).Sum(d => Math.Max(0, d.RemainingAmount));
            ResourceText.Text = $"Доступные месторождения ресурса «{ResourceName(processor.Resource)}»: {deposits:F1} ед. Остаток суммируется по известным месторождениям города.";
            ToggleButton.Content = processor.Enabled ? "Остановить предприятие" : "Запустить предприятие";
            ToggleButton.IsEnabled = true;
            NoticeText.Text = processor.Enabled ? "Предприятие включено. Производство обновляется игровым временем." : "Предприятие остановлено; добыча и переработка не выполняются.";
        }
        else if (plant != null)
        {
            TypeText.Text = "Энергогенерирующее предприятие";
            TechnologyText.Text = PowerName(plant.Source) + " электростанция";
            if (!CapacityEditor.IsKeyboardFocusWithin) CapacityEditor.Text = plant.CapacityPerMinute.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            ExtractionEditor.IsEnabled = YieldEditor.IsEnabled = false;
            CapacityEditor.IsEnabled = true;
            SettingsHint.Text = "Можно изменить установленную мощность. Расход топлива задаётся типом станции.";
            StatusText.Text = plant.Enabled ? "Вырабатывает электроэнергию" : "Остановлена";
            RateText.Text = $"{plant.CapacityPerMinute:F1} ед. электроэнергии/мин.";
            InputText.Text = plant.Source is PowerSource.Wind or PowerSource.Solar or PowerSource.Hydro
                ? "Возобновляемый источник; расход топлива не требуется."
                : $"Топливо: {plant.FuelPerMinute:F1} ед./мин. (материал «Топливо»).";
            OutputText.Text = "Электроэнергия для городского энергобаланса.";
            MetricPrimary.Text = $"Установленная мощность: {plant.CapacityPerMinute:F1} ед./мин.";
            MetricSecondary.Text = $"Выработка города: {state.ElectricityProduced:F1} · потребление: {state.ElectricityConsumed:F1} · дефицит: {state.ElectricityDeficit:F1} · накопитель: {state.ElectricityStored:F1}";
            ResourceText.Text = $"Запас топлива в городе: {state.Materials.GetValueOrDefault(MaterialType.Fuel):F1} ед. Расход топлива этой станции: {plant.FuelPerMinute:F1} ед./мин.";
            ToggleButton.Content = plant.Enabled ? "Остановить электростанцию" : "Запустить электростанцию";
            ToggleButton.IsEnabled = true;
            NoticeText.Text = plant.Enabled ? "Электростанция включена и участвует в городском энергобалансе." : "Электростанция отключена и не производит энергию.";
        }
        else
        {
            TypeText.Text = "Обычное рабочее здание";
            TechnologyText.Text = "Промышленное предприятие не настроено";
            StatusText.Text = "Нет производственной специализации";
            RateText.Text = "—";
            InputText.Text = "—";
            OutputText.Text = "—";
            MetricPrimary.Text = "Производство не настроено";
            MetricSecondary.Text = "Откройте менеджер промышленности и назначьте этому зданию переработку или генерацию энергии.";
            ResourceText.Text = "Для здания пока не назначено сырьё или энергетическое оборудование.";
            ToggleButton.IsEnabled = false;
            NoticeText.Text = "Это рабочее здание пока не является обрабатывающим или вырабатывающим предприятием.";
        }

        CityBalanceText.Text = $"Материалы: {(state.Materials.Count == 0 ? "нет запасов" : string.Join(" · ", state.Materials.OrderBy(x => x.Key).Select(x => $"{MaterialName(x.Key)}: {x.Value:F1}")))}\n" +
            $"Энергия: выработка {state.ElectricityProduced:F1} · потребление {state.ElectricityConsumed:F1} · дефицит {state.ElectricityDeficit:F1} · накопитель {state.ElectricityStored:F1}";
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        var building = world.City.Buildings.FirstOrDefault(b => b.Id == buildingId);
        var name = NameEditor.Text.Trim();
        if (building == null) { NoticeText.Text = "Здание уже удалено."; return; }
        if (string.IsNullOrWhiteSpace(name)) { NoticeText.Text = "Введите название предприятия."; return; }
        building.Name = name;
        world.City.Revision++;
        RefreshCard();
        NoticeText.Text = "Название предприятия сохранено.";
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var processor = world.City.Industry.Processors.FirstOrDefault(p => p.BuildingId == buildingId);
        var plant = world.City.Industry.PowerPlants.FirstOrDefault(p => p.BuildingId == buildingId);
        bool Number(string value, out double result) => double.TryParse(value,
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out result) && result > 0;
        if (processor != null)
        {
            if (!Number(ExtractionEditor.Text, out var extraction) || !Number(YieldEditor.Text, out var yield))
            { SettingsHint.Text = "Введите положительные числовые значения (например, 2 или 1.25)."; return; }
            processor.ExtractionPerMinute = extraction;
            processor.YieldPerResourceUnit = yield;
        }
        else if (plant != null)
        {
            if (!Number(CapacityEditor.Text, out var capacity))
            { SettingsHint.Text = "Мощность должна быть положительным числом."; return; }
            plant.CapacityPerMinute = capacity;
        }
        else { SettingsHint.Text = "Предприятие не найдено."; return; }
        world.City.Industry.Touch();
        RefreshCard();
        SettingsHint.Text = "Параметры сохранены.";
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        var processor = world.City.Industry.Processors.FirstOrDefault(p => p.BuildingId == buildingId);
        var plant = world.City.Industry.PowerPlants.FirstOrDefault(p => p.BuildingId == buildingId);
        if (processor != null) processor.Enabled = !processor.Enabled;
        else if (plant != null) plant.Enabled = !plant.Enabled;
        else return;
        world.City.Industry.Touch();
        RefreshCard();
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
        PowerSource.Coal => "Угольная", PowerSource.Oil => "Нефтяная", PowerSource.Gas => "Газовая",
        PowerSource.Wind => "Ветровая", PowerSource.Solar => "Солнечная", PowerSource.Hydro => "Гидро",
        _ => source.ToString()
    };
}
