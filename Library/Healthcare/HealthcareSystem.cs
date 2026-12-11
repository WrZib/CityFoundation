using Library.Models;
using Library.Simulation;

namespace Library.Healthcare;

public sealed class HealthcareSystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        var state = world.City.Healthcare;
        long ticks = world.Clock.ElapsedTicks;

        if (ticks % TimeSpan.TicksPerMinute != 0) return;

        long minute = ticks / TimeSpan.TicksPerMinute;
        if (minute <= state.LastProcessedMinute) return;
        state.LastProcessedMinute = minute;

        //Диспетчер и движение скорых
        AmbulanceService.Advance(world);
        //Обслуживание очередей в больницах
        PatientService.Advance(world);
    }
}