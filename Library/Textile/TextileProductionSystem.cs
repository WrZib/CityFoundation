using Library.Models;
using Library.Personnel;
using Library.Simulation;

namespace Library.Textile;

/// <summary>Uses one production slot per game minute, after the city has updated attendance and traffic.</summary>
public sealed class TextileProductionSystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        var state = world.City.Textile;
        long ticks = world.Clock.ElapsedTicks;
        if (state.Factories.Count == 0 || ticks % TimeSpan.TicksPerMinute != 0) return;
        long minute = ticks / TimeSpan.TicksPerMinute;
        if (minute <= state.LastProcessedMinute) return;
        state.LastProcessedMinute = minute;

        var active = state.Factories.Where(f => f.LastMinuteWork > 0 || f.Orders.Any(o => o.CanProcess)).ToArray();
        if (active.Length == 0) return;
        var workplaces = active.Select(f => f.BuildingId).ToHashSet();
        var employees = PersonnelService.WorkingAt(world, workplaces).ToLookup(e => e.WorkplaceId);
        foreach (var factory in active)
            if (ProcessFactory(world, factory, employees[factory.BuildingId])) state.Touch();
    }

    private static bool ProcessFactory(World world, TextileFactory factory, IEnumerable<WorkingEmployee> employees)
    {
        var workers = employees.GroupBy(e => e.Role).ToDictionary(g => g.Key, g => g.Count());
        var workshops = factory.Workshops.ToDictionary(w => w.Stage);
        var work = new Dictionary<TextileStage, int>();
        var used = new HashSet<Guid>();
        bool changed = false;
        var queue = factory.Orders.Where(o => o.CanProcess)
            .OrderByDescending(o => o.Priority).ThenBy(o => o.CreatedAt).ThenBy(o => o.Id);
        foreach (var order in queue)
        {
            var batch = order.Batch;
            if (batch.WorkDone == order.RequiredWork)
            {
                changed |= PostOrWait(world, factory, order);
                continue;
            }

            bool hadMaterials = batch.InputConsumed || batch.Allocation.Count > 0;
            if (!WarehouseService.TryReserve(factory.Warehouse, order))
            {
                changed |= SetStatus(order, OrderStatus.WaitingMaterials);
                continue;
            }
            changed |= !hadMaterials;

            var operation = order.Recipe.Operation;
            var workshop = workshops[operation.Stage];
            var line = workshop.Enabled ? workshop.Lines.Where(l => l.Enabled && !used.Contains(l.Id) &&
                l.Machines.Any(m => m.Enabled && m.Kind == operation.Machine)).OrderBy(l => l.Id).FirstOrDefault() : null;
            if (line == null)
            {
                changed |= SetStatus(order, OrderStatus.WaitingEquipment);
                continue;
            }

            int available = workers.GetValueOrDefault(operation.Role);
            if (available == 0)
            {
                changed |= SetStatus(order, OrderStatus.WaitingWorkers);
                continue;
            }

            // Consume only at the first work minute. Each selected machine takes one role-matched worker.
            if (!batch.InputConsumed)
            {
                WarehouseService.ClearReservation(factory.Warehouse, batch, true);
                batch.InputConsumed = true;
                ProductionOrderService.AddTotal(factory.Totals.Consumed, order.Recipe.Input, order.InputQuantity);
            }

            int labour = 0, assigned = 0;
            int remaining = order.RequiredWork - batch.WorkDone;
            foreach (var machine in line.Machines.Where(m => m.Enabled && m.Kind == operation.Machine)
                         .OrderByDescending(m => m.WorkPerMinute).ThenBy(m => m.Id))
            {
                if (assigned == available || labour == remaining) break;
                labour += Math.Min(machine.WorkPerMinute, remaining - labour);
                assigned++;
            }
            workers[operation.Role] = available - assigned;
            used.Add(line.Id);
            batch.LastLineId = line.Id;
            batch.WorkDone += labour;
            work[operation.Stage] = work.GetValueOrDefault(operation.Stage) + labour;
            changed = true;
            if (batch.WorkDone == order.RequiredWork) PostOrWait(world, factory, order);
            else order.Status = OrderStatus.Running;
        }

        foreach (var workshop in factory.Workshops)
        {
            int current = work.GetValueOrDefault(workshop.Stage);
            changed |= current != workshop.LastMinuteWork;
            workshop.LastMinuteWork = current;
        }
        if (changed) ProductionOrderService.TrimTerminalOrders(factory);
        return changed;
    }

    private static bool PostOrWait(World world, TextileFactory factory, ProductionOrder order) =>
        ProductionOrderService.TryPostOutput(world, factory, order) || SetStatus(order, OrderStatus.WaitingStorage);

    private static bool SetStatus(ProductionOrder order, OrderStatus status)
    {
        if (order.Status == status) return false;
        order.Status = status;
        return true;
    }
}
