using Library.Models;
using Library.Simulation;

namespace Library.Industry;

/// <summary>Minute-based resource conversion and electricity balance.</summary>
public sealed class ResourceAndEnergySystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        var state = world.City.Industry;
        long minute = world.Clock.ElapsedTicks / TimeSpan.TicksPerMinute;
        if (minute <= state.LastProcessedMinute) return;
        state.LastProcessedMinute = minute;

        bool changed = false;
        foreach (var processor in state.Processors.Where(p => p.Enabled))
        {
            double remaining = Math.Max(0, processor.ExtractionPerMinute);
            foreach (var deposit in world.ResourceDeposits.Where(d => d.Type == processor.Resource && d.RemainingAmount > 0)
                         .OrderBy(d => DistanceSquared(d, world, processor.BuildingId)))
            {
                if (remaining <= 0) break;
                double extracted = Math.Min(remaining, deposit.RemainingAmount);
                deposit.RemainingAmount -= extracted;
                remaining -= extracted;
                double output = extracted * Math.Max(0, processor.YieldPerResourceUnit);
                processor.StoredOutput += output;
                state.Materials[processor.Output] = state.Materials.GetValueOrDefault(processor.Output) + output;
                changed |= extracted > 0;
            }
        }

        double produced = 0;
        foreach (var plant in state.PowerPlants.Where(p => p.Enabled))
        {
            double output = Math.Max(0, plant.CapacityPerMinute);
            if (plant.Source is PowerSource.Coal or PowerSource.Oil or PowerSource.Gas)
            {
                var fuelType = plant.Source switch
                {
                    PowerSource.Coal => MaterialType.Fuel,
                    PowerSource.Oil => MaterialType.Fuel,
                    _ => MaterialType.Fuel
                };
                double required = Math.Max(0, plant.FuelPerMinute);
                double available = state.Materials.GetValueOrDefault(fuelType);
                double used = Math.Min(required, available);
                if (required > 0) output *= used / required;
                state.Materials[fuelType] = Math.Max(0, available - used);
            }
            produced += output;
        }

        // Baseline municipal demand plus a small load for each active industrial workplace.
        double textileLoad = world.City.Textile.Factories.Sum(f => f.LastMinuteWork) * .02;
        double demand = 1 + world.City.Buildings.Count(b => b.Kind == Library.Population.BuildingKind.Workplace) * .15
            + textileLoad;
        state.ElectricityProduced = produced;
        state.ElectricityConsumed = Math.Min(produced + state.ElectricityStored, demand);
        state.ElectricityDeficit = Math.Max(0, demand - state.ElectricityConsumed);
        state.ElectricityStored = Math.Max(0, state.ElectricityStored + produced - demand);
        changed = true;
        if (changed) state.Touch();
    }

    private static double DistanceSquared(ResourceDeposit deposit, World world, Guid buildingId)
    {
        var building = world.City.Buildings.FirstOrDefault(b => b.Id == buildingId);
        if (building == null) return double.MaxValue;
        double dx = deposit.CenterX - building.Cell.X, dy = deposit.CenterY - building.Cell.Y;
        return dx * dx + dy * dy;
    }
}
