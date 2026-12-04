using Library.Models;
using Library.Simulation;
using System;

namespace Library.Pedestrian;

/// <summary>
/// Система симуляции потоков людей и износа пешеходной инфраструктуры.
/// Подключается к SimulationEngine через ISimulationSystem.
/// </summary>
public class PedestrianFlowService : ISimulationSystem
{
    private readonly PedestrianNetwork _network;
    private readonly Random _random;

    public PedestrianFlowService(PedestrianNetwork network)
    {
        _network = network ?? throw new ArgumentNullException(nameof(network));
        _random = new Random();
    }

    /// <summary>
    /// Метод обновления системы. Вызывается каждый игровой тик.
    /// Обновляет состояние всех пешеходных зон.
    /// </summary>
    public void Update(World world, TimeSpan deltaTime)
    {
        foreach (var zone in _network.Zones)
            zone.SimulateDay(_random);
    }
}