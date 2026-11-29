using Library.Models;
using Library.Population;
using Library.Transport;

namespace Library.Simulation;

public static class CitySimulation
{
    public static SimulationEngine Create(World world)
    {
        var engine = new SimulationEngine(world);
        engine.AddSystem(new HousingWearSystem());
        engine.AddSystem(new DemographySystem());
        engine.AddSystem(new PopulationSystem());
        engine.AddSystem(new TransitSystem());
        engine.AddSystem(new TrafficSystem());
        return engine;
    }
}
