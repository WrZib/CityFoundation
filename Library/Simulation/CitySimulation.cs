using Library.Commerce;
using Library.ConstructionIndustry;
using Library.FireService;
using Library.Finance;
using Library.Industry;
using Library.Mining;
using Library.Models;
using Library.Population;
using Library.Textile;
using Library.Transport;
using Library.Healthcare;
using Library.Education;
using Library.Industry;

using Library.PoliceService;

namespace Library.Simulation;

public static class CitySimulation
{
    public static SimulationEngine Create(World world)
    {
        var engine = new SimulationEngine(world);
        var extractionSystem = new ResourceExtractionSystem(world);
        world.ExtractionSystem = extractionSystem;
        var extractionProvider = new ExtractionSiteProvider(extractionSystem);
        world.ActivitySites.Register(extractionProvider);
        engine.AddSystem(extractionSystem);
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
        engine.AddSystem(new CommerceSystem());
        engine.AddSystem(new ConstructionIndustrySystem());
        engine.AddSystem(new FireSimulationSystem());
        engine.AddSystem(new PoliceSimulationSystem());
        engine.AddSystem(new FinanceSystem());
        engine.AddSystem(new AutoPlantSystem());
        engine.AddSystem(new FactoryWorkshopSystem());
        return engine;
    }
}
