using System;

namespace Library.Pedestrian;

/// <summary>
/// Типы пешеходных зон согласно варианту 16.
/// </summary>
public enum PedestrianZoneType
{
    Park,           // Парк: высокая посещаемость, медленный износ
    BikePath,       // Велодорожка: средняя посещаемость, быстрый износ
    WalkingTrail    // Прогулочная тропа: низкая посещаемость, естественный износ
}

/// <summary>
/// Сущность пешеходной зоны. Хранит состояние и параметры износа.
/// </summary>
public class PedestrianZone
{
    public Guid Id { get; set; }
    public int CenterX { get; set; }
    public int CenterY { get; set; }
    public PedestrianZoneType Type { get; set; }
    public int Size { get; set; }      // Условная площадь/длина
    public int Condition { get; set; } // Состояние 0-100%
    public int DailyVisitors { get; set; }

    public PedestrianZone(Guid id, int centerX, int centerY, PedestrianZoneType type, int size)
    {
        Id = id;
        CenterX = centerX;
        CenterY = centerY;
        Type = type;
        Size = size;
        Condition = 100;
        DailyVisitors = 0;
    }

    /// <summary>
    /// Ежедневная симуляция: расчет посетителей и износа покрытия.
    /// </summary>
    public void SimulateDay(Random random)
    {
        int baseVisitors = Type switch
        {
            PedestrianZoneType.Park => Size * 5,
            PedestrianZoneType.BikePath => Size * 3,
            _ => Size * 2
        };

        DailyVisitors = Math.Max(0, baseVisitors + random.Next(-15, 15));

        // Износ: 1 единица состояния на каждые 8 посетителей
        int wear = DailyVisitors / 8;
        Condition = Math.Max(0, Condition - wear);
    }

    /// <summary>
    /// Ремонт зоны, восстанавливающий 25% состояния.
    /// </summary>
    public void Repair()
    {
        Condition = Math.Min(100, Condition + 25);
    }
}