using Library.Models;

namespace Library.Simulation;

public interface ISimulationSystem
{
    void Update(World world, TimeSpan gameTimeStep);
}

/// <summary>One real second is one game minute at x1; model updates use fixed one-second game steps.</summary>
public sealed class SimulationEngine(World world)
{
    private readonly List<ISimulationSystem> systems = new();
    public void AddSystem(ISimulationSystem system) => systems.Add(system);

    public void Advance(TimeSpan realElapsed)
    {
        if (realElapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(realElapsed));
        var clock = world.Clock;
        if (clock.IsPaused) return;
        AdvanceGameTime(TimeSpan.FromTicks(checked(realElapsed.Ticks * 60 * clock.Speed)));
    }

    /// <summary>Explicit calendar stepping is also available while paused and preserves the selected speed.</summary>
    public void AdvanceGameTime(TimeSpan gameElapsed)
    {
        if (gameElapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(gameElapsed));
        var clock = world.Clock;
        clock.PendingTicks = checked(clock.PendingTicks + gameElapsed.Ticks);
        while (clock.PendingTicks >= TimeSpan.TicksPerSecond)
        {
            clock.Step(TimeSpan.TicksPerSecond);
            clock.PendingTicks -= TimeSpan.TicksPerSecond;
            foreach (var system in systems) system.Update(world, TimeSpan.FromSeconds(1));
        }
    }
}
