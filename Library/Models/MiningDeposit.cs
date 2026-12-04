using Library.Population;
using System;

namespace Library.Models;

/// <summary>
/// Месторождение природного ресурса (пассивная сущность).
/// Переименовано в MiningDeposit для избежания конфликтов имен.
/// </summary>
public class MiningDeposit
{
    public Guid Id { get; set; }
    public MapPosition Position { get; set; }
    public ResourceType Type { get; set; }
    public int TotalReserve { get; set; }
    public int ExtractionDifficulty { get; set; } // 1-10

    public MiningDeposit(Guid id, MapPosition position, ResourceType type, int totalReserve, int difficulty)
    {
        Id = id;
        Position = position;
        Type = type;
        TotalReserve = totalReserve;
        ExtractionDifficulty = Math.Clamp(difficulty, 1, 10);
    }
}