namespace Library.Incidents;

public sealed class RandomIncidentSettings
{
    internal const int MinutesPerDay = 24 * 60;
    public bool Enabled { get; set; }
    public long LastCheckedDay { get; set; } = -1;
    public RandomIncidentRule Tornado { get; set; } = new() { Chance = 1 };
    public RandomIncidentRule FallenTree { get; set; } = new() { Chance = 4 };
    public RandomIncidentRule Breakdown { get; set; } = new() { Chance = 12 };
    public RandomIncidentRule Dump { get; set; } = new() { Chance = 3 };

    // Проверяет, что после загрузки все четыре правила и день проверки пригодны для симуляции.
    internal bool IsValid(long currentDay) => LastCheckedDay >= -1 && LastCheckedDay <= currentDay &&
        new[] { Tornado, FallenTree, Breakdown, Dump }.All(rule => rule != null &&
            rule.Chance is >= 0 and <= 100 && (rule.ScheduledMinute is null or >= 0 and < MinutesPerDay));
}

public sealed class RandomIncidentRule
{
    public bool Enabled { get; set; } = true;
    public int Chance { get; set; }
    public int? ScheduledMinute { get; set; }
}
