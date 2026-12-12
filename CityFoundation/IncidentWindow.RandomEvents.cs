using System.Windows;
using System.Windows.Media;
using Library.Incidents;

namespace CityFoundation;

public partial class IncidentWindow
{
    private sealed class RandomRuleRow(string name, Scenario scenario, RandomIncidentRule rule)
    {
        public string Name { get; } = name;
        public string ChanceLabel => $"Шанс события «{Name}»";
        public Geometry Icon { get; } = IconFor(scenario);
        public bool Enabled { get; set; } = rule.Enabled;
        public string Chance { get; set; } = rule.Chance.ToString();
        internal RandomIncidentRule Rule { get; } = rule;
    }

    // Возвращает знак для заголовка окна и для строки того же события в настройках.
    private static Geometry IconFor(Scenario? value) => Geometry.Parse(value switch
    {
        Scenario.Tornado => "M1,2 C14,0 16,4 7,5 C0,6 5,8 10,7 C13,8 9,10 5,10 L8,12",
        Scenario.FallenTree => "M7,1 L13,12 H1 Z M7,5 V8 M7,10 H7.1",
        Scenario.Breakdown => "M9,1 C6,1 5,3 5.7,5 L1.5,9.3 A1.5,1.5 0 0 0 3.7,11.5 L8,7.2 C11,8 13,6 13,3 L11,5 L9,3 Z",
        Scenario.Dump => "M1,1 H13 V9 H6 L3,12 V9 H1 Z M7,3 V5.5 M7,7 H7.1",
        Scenario.RandomEvents => "M2,2 H12 V12 H2 Z M4,4 H5 M7,7 H8 M9,10 H10",
        _ => "M1,3 H5 M8,3 H13 M5,1 V5 M1,9 H8 M11,9 H13 M8,7 V11"
    });

    // Загружает настройки текущего города в редактируемые поля.
    private void LoadRandomEventRules()
    {
        var settings = world.City.Incidents.RandomEvents;
        RandomEventsEnabled.IsChecked = settings.Enabled;
        RandomEventRules.ItemsSource = new RandomRuleRow[]
        {
            new("Торнадо", Scenario.Tornado, settings.Tornado),
            new("Дерево на дороге", Scenario.FallenTree, settings.FallenTree),
            new("Поломка машины", Scenario.Breakdown, settings.Breakdown),
            new("Свалка", Scenario.Dump, settings.Dump)
        };
    }

    // Проверяет все шансы до применения, чтобы ошибочный ввод не сохранял часть настроек.
    private void SaveRandomEvents_Click(object sender, RoutedEventArgs e)
    {
        if (!Ready() || RandomEventRules.ItemsSource is not RandomRuleRow[] rows) return;
        var chances = new int[rows.Length];
        for (int i = 0; i < rows.Length; i++)
            if (!int.TryParse(rows[i].Chance, out chances[i]) || chances[i] is < 0 or > 100)
            {
                Feedback.Text = $"Для события «{rows[i].Name}» введите целый шанс от 0 до 100.";
                return;
            }

        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].Rule.Enabled = rows[i].Enabled;
            rows[i].Rule.Chance = chances[i];
            if (!rows[i].Enabled || chances[i] == 0) rows[i].Rule.ScheduledMinute = null;
        }
        var settings = world.City.Incidents.RandomEvents;
        bool enabled = RandomEventsEnabled.IsChecked == true;
        if (enabled != settings.Enabled)
            settings.LastCheckedDay = -1;
        settings.Enabled = enabled;
        Feedback.Text = settings.Enabled ? "Настройки сохранены. Случайные события включены." :
            "Настройки сохранены. Случайные события выключены.";
    }
}
