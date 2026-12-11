using Library.Models;
using Library.Population;
using Library.Textile;
using Library.Transport;
using Library.Healthcare;
using Library.Education;
using Library.Industry;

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
        engine.AddSystem(new ScheduledTransportSystem());
        engine.AddSystem(new TextileProductionSystem());
        engine.AddSystem(new HealthcareSystem());
        engine.AddSystem(new EducationSystem());
        engine.AddSystem(new ResourceAndEnergySystem());
        return engine;
    }
}
