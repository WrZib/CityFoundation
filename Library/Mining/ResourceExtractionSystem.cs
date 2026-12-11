using System;
using System.Collections.Generic;
using System.Linq;
using Library.Models;
using Library.Simulation;

namespace Library.Mining;

/// <summary>
/// Основная система симуляции добычи ресурсов.
/// Интегрируется в игровой цикл через ISimulationSystem.
/// Использует существующий список ResourceDeposits из World.
/// </summary>
public class ResourceExtractionSystem : ISimulationSystem
{
    private readonly World _world;
    public List<ExtractionSite> Sites { get; } = new();
    public ResourceStorage Storage { get; } = new();
    public double TotalResourcesExtractedToday { get; private set; }

    public ResourceExtractionSystem(World world)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));
    }

    /// <summary>
    /// Создание нового предприятия добычи на указанном месторождении.
    /// </summary>
    public ExtractionSite CreateSite(ResourceDeposit deposit, int extractionRate)
    {
        var site = new ExtractionSite(
            Guid.NewGuid(),
            deposit.Id,
            deposit.CenterX,
            deposit.CenterY,
            deposit.Type,
            extractionRate
        );
        Sites.Add(site);
        return site;
    }

    /// <summary>
    /// Метод обновления системы. Вызывается каждый игровой тик.
    /// Добыча происходит раз в день.
    /// </summary>
    public void Update(World world, TimeSpan deltaTime)
    {
        TotalResourcesExtractedToday = 0;
        int availableWorkers = 100; // Условный пул рабочих

        foreach (var site in Sites)
        {
            // Находим месторождение по Id из существующего списка ResourceDeposits
            var deposit = world.ResourceDeposits?.FirstOrDefault(d => d.Id == site.DepositId);
            if (deposit != null)
            {
                double extracted = site.SimulateDay(deposit, availableWorkers);
                if (extracted > 0)
                {
                    Storage.AddResource(site.Type, extracted);
                    TotalResourcesExtractedToday += extracted;
                    availableWorkers = Math.Max(0, availableWorkers - site.WorkersCount);
                }
            }
        }
    }
}