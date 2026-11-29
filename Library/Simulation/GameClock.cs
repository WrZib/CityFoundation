namespace Library.Simulation;

public sealed class GameClock
{
    public static readonly DateTime Epoch = new(2000, 1, 1);
    public long ElapsedTicks { get; private set; }
    public long PendingTicks { get; internal set; }
    public int Speed { get; private set; } = 1;
    public bool IsPaused { get; private set; }
    public DateTime Now => Epoch.AddTicks(ElapsedTicks);

    public void SetSpeed(int speed)
    {
        if (speed is not (1 or 10 or 100)) throw new ArgumentOutOfRangeException(nameof(speed));
        Speed = speed;
    }
    public void SetPaused(bool paused) => IsPaused = paused;
    internal void Step(long ticks) => ElapsedTicks = checked(ElapsedTicks + ticks);

    public static GameClock Restore(long elapsedTicks, long pendingTicks, int speed, bool paused)
    {
        if (elapsedTicks < 0 || elapsedTicks > DateTime.MaxValue.Ticks - Epoch.Ticks ||
            pendingTicks < 0 || pendingTicks >= TimeSpan.TicksPerSecond)
            throw new ArgumentOutOfRangeException(nameof(elapsedTicks));
        var clock = new GameClock { ElapsedTicks = elapsedTicks, PendingTicks = pendingTicks, IsPaused = paused };
        // Resume earlier 2x and 4x saves at normal speed.
        clock.SetSpeed(speed is 2 or 4 ? 1 : speed);
        return clock;
    }
}
