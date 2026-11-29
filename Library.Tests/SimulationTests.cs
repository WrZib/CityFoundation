using CityFoundation.ViewModels;
using Library.Models;
using Library.Simulation;
using Xunit;

namespace Library.Tests;

public class SimulationTests
{
    [Theory]
    [InlineData(1, 60)] [InlineData(10, 600)] [InlineData(100, 6000)]
    public void SpeedControlsActualElapsedGameTime(int speed, int expectedSeconds)
    {
        var world = new World(); world.Clock.SetSpeed(speed);
        var engine = new SimulationEngine(world);
        engine.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(expectedSeconds, TimeSpan.FromTicks(world.Clock.ElapsedTicks).TotalSeconds);
    }

    [Fact]
    public void PauseFreezesTimeAndSystemsWithoutAccumulatingCatchUp()
    {
        var world = new World(); var engine = new SimulationEngine(world); var system = new Counter();
        engine.AddSystem(system);
        world.Clock.SetPaused(true); engine.Advance(TimeSpan.FromHours(1));
        Assert.Equal(0, world.Clock.ElapsedTicks); Assert.Equal(0, system.Updates);
        world.Clock.SetPaused(false); engine.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(60, system.Updates);
        Assert.Equal(TimeSpan.FromMinutes(1).Ticks, world.Clock.ElapsedTicks);
    }

    [Fact]
    public void FixedStepsAreIndependentOfFrameCadenceAndPreserveRemainder()
    {
        var a = new World(); var b = new World();
        var first = new SimulationEngine(a); var second = new SimulationEngine(b);
        first.Advance(TimeSpan.FromTicks(101_111));
        Assert.Equal(0, a.Clock.ElapsedTicks);
        var snapshot = GameClock.Restore(a.Clock.ElapsedTicks, a.Clock.PendingTicks, 1, false);
        a.Clock = snapshot;
        first.Advance(TimeSpan.FromTicks(8_898_889));
        for (int i = 0; i < 90; i++) second.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Equal(b.Clock.ElapsedTicks, a.Clock.ElapsedTicks);
        Assert.Equal(b.Clock.PendingTicks, a.Clock.PendingTicks);
    }

    [Fact]
    public void InvalidTimeSettingsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GameClock().SetSpeed(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => GameClock.Restore(-1, 0, 1, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => GameClock.Restore(0, TimeSpan.TicksPerSecond, 1, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationEngine(new World()).Advance(TimeSpan.FromTicks(-1)));
    }

    [Fact]
    public void ViewModelCommandsDriveModelAndExplainRejectionWhileBusy()
    {
        var vm = new MainViewModel();
        Assert.True(vm.PauseCommand.CanExecute(null));
        vm.PauseCommand.Execute(null); Assert.Contains("Мир ещё не готов", vm.Notifications.History[0].Message);
        var world = new World(); vm.Attach(world);
        Assert.True(vm.IsSpeed1);
        vm.SpeedCommand.Execute("10"); vm.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("01.01.2000 00:10", vm.GameDate); Assert.True(vm.IsSpeed10);
        vm.PauseCommand.Execute(null); Assert.True(world.Clock.IsPaused); Assert.Equal("Пуск", vm.PauseLabel);
        vm.Advance(TimeSpan.FromSeconds(10)); Assert.Equal("01.01.2000 00:10", vm.GameDate);
        vm.IsBusy = true; Assert.True(vm.SpeedCommand.CanExecute("1"));
        vm.SpeedCommand.Execute("1"); Assert.Equal(10, world.Clock.Speed);
        Assert.Contains("другая операция", vm.Notifications.History[0].Message);
        vm.IsBusy = false; vm.SpeedCommand.Execute("100"); Assert.False(world.Clock.IsPaused);
        Assert.True(vm.IsSpeed100); Assert.False(vm.IsSpeed10);
        vm.Advance(TimeSpan.FromSeconds(1)); Assert.Equal("01.01.2000 01:50", vm.GameDate);
    }

    [Fact]
    public void AttachReplacesWorldAndEngineTogether()
    {
        var vm = new MainViewModel(); var old = new World(); vm.Attach(old);
        var next = new World(); vm.Attach(next); vm.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0, old.Clock.ElapsedTicks);
        Assert.Equal(TimeSpan.FromMinutes(1).Ticks, next.Clock.ElapsedTicks);
    }

    private sealed class Counter : ISimulationSystem
    {
        public int Updates { get; private set; }
        public void Update(World world, TimeSpan gameTimeStep)
        {
            Assert.Equal(TimeSpan.FromSeconds(1), gameTimeStep);
            Updates++;
        }
    }
}
