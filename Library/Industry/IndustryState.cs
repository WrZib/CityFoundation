namespace Library.Industry;

/// <summary>Persistent state for resource processing and municipal energy production.</summary>
public sealed class IndustryState
{
    public List<ProcessingFacility> Processors { get; set; } = new();
    public List<PowerFacility> PowerPlants { get; set; } = new();
    public Dictionary<MaterialType, double> Materials { get; set; } = new();
    public double ElectricityStored { get; set; }
    public double ElectricityProduced { get; set; }
    public double ElectricityConsumed { get; set; }
    public double ElectricityDeficit { get; set; }
    public long LastProcessedMinute { get; set; }
    public long Revision { get; set; }
    public void Touch() => Revision++;
}

public enum MaterialType { Stone, IronOre, CopperOre, RefinedIron, RefinedCopper, Fuel, ConstructionAggregate, Glass }
public enum PowerSource { Coal, Oil, Gas, Wind, Solar, Hydro }

/// <summary>Processes nearby natural deposits into usable industrial materials.</summary>
public sealed class ProcessingFacility
{
    public Guid BuildingId { get; set; }
    public bool Enabled { get; set; } = true;
    public Library.Models.ResourceType Resource { get; set; }
    public MaterialType Output { get; set; }
    public double ExtractionPerMinute { get; set; } = 2;
    public double YieldPerResourceUnit { get; set; } = 1;
    public double StoredOutput { get; set; }
}

/// <summary>Produces electricity; fuelled plants consume the corresponding processed material.</summary>
public sealed class PowerFacility
{
    public Guid BuildingId { get; set; }
    public bool Enabled { get; set; } = true;
    public PowerSource Source { get; set; }
    public double CapacityPerMinute { get; set; } = 10;
    public double FuelPerMinute { get; set; } = 1;
}
