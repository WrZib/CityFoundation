using Library.Models;
using Library.Population;

namespace Library.Industry;

/// <summary>Attaches industrial roles to already constructed workplace buildings.</summary>
public sealed class IndustryService
{
    public ProcessingFacility RegisterProcessor(World world, Guid buildingId, ResourceType resource,
        MaterialType output, double extractionPerMinute = 2, double yield = 1)
    {
        EnsureWorkplace(world, buildingId);
        if (resource is ResourceType.None or ResourceType.Water)
            throw new ArgumentException("Для переработки выберите твёрдый ресурс или углеводород.", nameof(resource));
        if (extractionPerMinute <= 0 || yield <= 0) throw new ArgumentOutOfRangeException(nameof(extractionPerMinute));
        var state = world.City.Industry;
        if (state.Processors.Any(p => p.BuildingId == buildingId))
            throw new InvalidOperationException("На этом предприятии уже настроена переработка.");
        var facility = new ProcessingFacility { BuildingId = buildingId, Resource = resource, Output = output,
            ExtractionPerMinute = extractionPerMinute, YieldPerResourceUnit = yield };
        state.Processors.Add(facility);
        state.Touch();
        return facility;
    }

    public PowerFacility RegisterPowerPlant(World world, Guid buildingId, PowerSource source,
        double capacityPerMinute = 10, double fuelPerMinute = 1)
    {
        EnsureWorkplace(world, buildingId);
        if (capacityPerMinute <= 0 || fuelPerMinute < 0) throw new ArgumentOutOfRangeException(nameof(capacityPerMinute));
        var state = world.City.Industry;
        if (state.PowerPlants.Any(p => p.BuildingId == buildingId))
            throw new InvalidOperationException("На этом предприятии уже настроена электростанция.");
        var plant = new PowerFacility { BuildingId = buildingId, Source = source,
            CapacityPerMinute = capacityPerMinute, FuelPerMinute = fuelPerMinute };
        state.PowerPlants.Add(plant);
        state.Touch();
        return plant;
    }

    public static void RemoveForBuilding(World world, Guid buildingId)
    {
        var state = world.City.Industry;
        state.Processors.RemoveAll(p => p.BuildingId == buildingId);
        state.PowerPlants.RemoveAll(p => p.BuildingId == buildingId);
        state.Touch();
    }

    private static void EnsureWorkplace(World world, Guid id)
    {
        if (!world.City.Buildings.Any(b => b.Id == id && b.Kind == BuildingKind.Workplace))
            throw new InvalidOperationException("Промышленный объект должен быть существующим зданием рабочего назначения.");
    }
}
