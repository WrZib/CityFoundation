using System;
using Library.Models;

namespace Library.Mining;

/// <summary>
/// Предприятие по добыче ресурсов (шахта, вышка, лесопилка).
/// </summary>
public class ExtractionSite
{
    public Guid BuildingId { get; set; }
    public Guid Id { get; set; }
    public int DepositId { get; set; } // Ссылка на ResourceDeposit.Id
    public int CenterX { get; set; }
    public int CenterY { get; set; }
    public ResourceType Type { get; set; }
    public int BaseExtractionRate { get; set; }
    public int WorkersCount { get; set; }
    public bool IsActive { get; set; }
    public double TotalExtracted { get; set; }

    public ExtractionSite(Guid id, int depositId, int centerX, int centerY, ResourceType type, int rate)
    {
        Id = id;
        DepositId = depositId;
        CenterX = centerX;
        CenterY = centerY;
        Type = type;
        BaseExtractionRate = rate;
        WorkersCount = 0;
        IsActive = false;
        TotalExtracted = 0;
    }

    /// <summary>
    /// Расчет суточной добычи с учетом богатства месторождения.
    /// </summary>
    public double SimulateDay(ResourceDeposit deposit, int availableWorkers)
    {
        if (!IsActive || deposit.RemainingAmount <= 0) return 0;

        int requiredWorkers = Math.Max(1, BaseExtractionRate / 10);
        WorkersCount = Math.Min(availableWorkers, requiredWorkers);
        if (WorkersCount == 0) return 0;

        // Эффективность зависит от богатства месторождения (Richness)
        double efficiencyFactor = Math.Max(0.1, deposit.Richness);

        double dailyExtraction = Math.Min(
            deposit.RemainingAmount,
            (BaseExtractionRate * WorkersCount * efficiencyFactor) / 10.0
        );

        deposit.RemainingAmount -= dailyExtraction;
        TotalExtracted += dailyExtraction;
        return dailyExtraction;
    }
}