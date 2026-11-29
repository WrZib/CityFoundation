using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Simulation;

namespace Library.Textile;

internal static class TextileValidation
{
    private const int MaxMachineWork = 50;
    private const long MaxTotal = 1_000_000_000_000;

    internal static void Validate(World world, IReadOnlyDictionary<Guid, CityBuilding> buildings)
    {
        var state = world.City.Textile;
        if (state == null || state.Factories == null || state.Factories.Count > TextileFactoryService.FactoryLimit ||
            state.LastProcessedMinute < 0 || state.LastProcessedMinute > world.Clock.ElapsedTicks / TimeSpan.TicksPerMinute)
            throw Invalid("Недопустимое состояние модуля или отметка расчёта.");

        var ids = new HashSet<Guid>();
        var managedBuildings = world.City.Personnel.Sites.Select(s => s.BuildingId).ToHashSet();
        var factoryBuildings = new HashSet<Guid>();
        foreach (var factory in state.Factories)
        {
            if (factory == null || !factoryBuildings.Add(factory.BuildingId) ||
                !buildings.TryGetValue(factory.BuildingId, out var building) || building.Kind != BuildingKind.Workplace ||
                !managedBuildings.Contains(factory.BuildingId))
                throw Invalid("Фабрика должна быть связана с единственным рабочим зданием и кадровой площадкой.");

            var lines = ValidateEquipment(factory, ids);
            ValidateStockAndOrders(factory, ids, lines, world.Clock.Now);
            if (factory.History == null || factory.History.Count > TextileFactoryService.HistoryLimit || factory.History.Any(e =>
                e == null || !ValidDate(e.Date, world.Clock.Now) || string.IsNullOrWhiteSpace(e.Message) || e.Message.Length > 350))
                throw Invalid("Неверная запись производственной истории.");
        }
    }

    private static Dictionary<Guid, TextileStage> ValidateEquipment(TextileFactory factory, HashSet<Guid> ids)
    {
        if (factory.Workshops == null || factory.Workshops.Count != Enum.GetValues<TextileStage>().Length)
            throw Invalid("У фабрики должны быть прядильный, ткацкий и швейный цеха.");
        var stages = new HashSet<TextileStage>();
        var lines = new Dictionary<Guid, TextileStage>();
        foreach (var workshop in factory.Workshops)
        {
            int maxWork = TextileFactoryService.LineLimit * TextileFactoryService.MachineLimit * MaxMachineWork;
            if (workshop == null || !Unique(workshop.Id, ids) || !Enum.IsDefined(workshop.Stage) || !stages.Add(workshop.Stage) ||
                workshop.LastMinuteWork < 0 || workshop.LastMinuteWork > maxWork ||
                workshop.Lines == null || workshop.Lines.Count is < 1 or > TextileFactoryService.LineLimit)
                throw Invalid("Некорректный цех или состав его линий.");
            foreach (var line in workshop.Lines)
            {
                if (line == null || !Unique(line.Id, ids) || !PersonnelService.ValidName(line.Name) ||
                    line.Machines == null || line.Machines.Count is < 1 or > TextileFactoryService.MachineLimit)
                    throw Invalid("Некорректная производственная линия.");
                lines.Add(line.Id, workshop.Stage);
                if (line.Machines.Any(m => m == null || !Unique(m.Id, ids) ||
                    m.Kind != TextileCatalog.Machine(workshop.Stage) || m.WorkPerMinute is < 1 or > MaxMachineWork))
                    throw Invalid("Оборудование не соответствует линии или имеет недопустимую производительность.");
            }
        }
        return lines;
    }

    private static void ValidateStockAndOrders(TextileFactory factory, HashSet<Guid> ids, Dictionary<Guid, TextileStage> lines, DateTime now)
    {
        var warehouse = factory.Warehouse;
        if (warehouse == null || warehouse.Lots == null || warehouse.Lots.Count > WarehouseService.LotLimit)
            throw Invalid("Склад отсутствует или содержит слишком много партий.");
        var lots = new Dictionary<Guid, StockLot>();
        foreach (var lot in warehouse.Lots)
        {
            if (lot == null || !Unique(lot.Id, ids) || !Enum.IsDefined(lot.Material) || !ValidDate(lot.ReceivedAt, now) ||
                lot.Quantity is < 1 or > WarehouseService.CapacityLimit || lot.Reserved < 0 || lot.Reserved > lot.Quantity)
                throw Invalid("Неверная складская партия.");
            lots.Add(lot.Id, lot);
        }
        foreach (var storage in Enum.GetValues<StorageKind>())
            if (warehouse.Capacity(storage) is < 1 or > WarehouseService.CapacityLimit ||
                WarehouseService.Used(warehouse, storage) > warehouse.Capacity(storage))
                throw Invalid("Превышена вместимость отдельной категории склада.");

        if (factory.Orders == null || factory.Orders.Count > ProductionOrderService.ActiveLimit + ProductionOrderService.TerminalLimit ||
            factory.Orders.Any(o => o == null) || factory.Orders.Count(o => !o.Terminal) > ProductionOrderService.ActiveLimit ||
            factory.Orders.Count(o => o.Terminal) > ProductionOrderService.TerminalLimit)
            throw Invalid("Превышен допустимый размер списка заказов.");

        var held = new Dictionary<Guid, int>();
        foreach (var order in factory.Orders)
        {
            if (!Unique(order.Id, ids) || !TextileCatalog.Recipes.Contains(order.Recipe) ||
                !Enum.IsDefined(order.Status) || order.Units is < 1 or > ProductionOrderService.MaxUnits ||
                order.Priority is < 0 or > ProductionOrderService.MaxPriority ||
                !ValidDate(order.CreatedAt, now) || order.Terminal != order.FinishedAt.HasValue ||
                order.FinishedAt is DateTime end && (end < order.CreatedAt || end > now))
                throw Invalid("Неверная технологическая карта, дата или параметры заказа.");
            if (order.InputQuantity > warehouse.Capacity(TextileCatalog.Material(order.Recipe.Input).Storage) ||
                order.ExpectedOutput > warehouse.Capacity(TextileCatalog.Material(order.Recipe.Output).Storage))
                throw Invalid("Заказ превышает вместимость склада.");

            ValidateBatch(order, ids, lines, lots, held);
        }
        if (lots.Values.Any(l => l.Reserved != held.GetValueOrDefault(l.Id)))
            throw Invalid("Резервы складских партий не совпадают с заказами.");

        var totals = factory.Totals;
        if (totals == null || !ValidTotals(totals.Consumed) || !ValidTotals(totals.Produced) || !ValidTotals(totals.Lost) ||
            totals.CompletedOrders < factory.Orders.Count(o => o.Status == OrderStatus.Completed) || totals.CompletedOrders > MaxTotal ||
            totals.Lost.Any(pair => pair.Value > totals.Consumed.GetValueOrDefault(pair.Key)))
            throw Invalid("Некорректные накопленные показатели производства.");
        foreach (var material in TextileCatalog.Materials)
        {
            if (totals.Consumed.GetValueOrDefault(material.Kind) <
                    factory.Orders.Where(o => o.Batch.InputConsumed && o.Recipe.Input == material.Kind).Sum(o => o.InputQuantity) ||
                totals.Produced.GetValueOrDefault(material.Kind) <
                    factory.Orders.Where(o => o.Recipe.Output == material.Kind).Sum(o => o.Batch.PostedOutput) ||
                totals.Lost.GetValueOrDefault(material.Kind) < factory.Orders
                    .Where(o => o.Status == OrderStatus.Cancelled && o.Batch.InputConsumed && o.Recipe.Input == material.Kind)
                    .Sum(o => o.InputQuantity))
                throw Invalid("Производственные показатели не соответствуют обработанным партиям.");
        }
    }

    private static void ValidateBatch(ProductionOrder order, HashSet<Guid> ids, Dictionary<Guid, TextileStage> lines,
        Dictionary<Guid, StockLot> lots, Dictionary<Guid, int> held)
    {
        var batch = order.Batch;
        if (batch == null || !Unique(batch.Id, ids) || batch.Allocation == null ||
            batch.Allocation.Count > WarehouseService.LotLimit || batch.WorkDone < 0 || batch.WorkDone > order.RequiredWork ||
            batch.InputConsumed != (batch.WorkDone > 0) || batch.LastLineId.HasValue != batch.InputConsumed ||
            batch.LastLineId is Guid line && (!lines.TryGetValue(line, out var stage) || stage != order.Recipe.Operation.Stage) ||
            batch.PostedOutput != (order.Status == OrderStatus.Completed ? order.ExpectedOutput : 0))
            throw Invalid("Производственная партия не согласована с заказом и линией.");

        bool hasReservation = batch.Allocation.Count > 0;
        bool done = batch.WorkDone == order.RequiredWork;
        if (hasReservation && (batch.InputConsumed || order.Terminal || order.Status is OrderStatus.Draft or OrderStatus.WaitingMaterials) ||
            order.Status is OrderStatus.Draft or OrderStatus.WaitingMaterials && batch.InputConsumed ||
            order.Status is OrderStatus.Completed or OrderStatus.WaitingStorage && !done ||
            order.Status == OrderStatus.Running && (!batch.InputConsumed || done) ||
            order.Status is OrderStatus.WaitingWorkers or OrderStatus.WaitingEquipment && (done || !batch.InputConsumed && !hasReservation))
            throw Invalid("Статус заказа не соответствует резерву, прогрессу или выпуску.");

        int quantity = 0;
        var seen = new HashSet<Guid>();
        foreach (var allocation in batch.Allocation)
        {
            if (allocation == null || !seen.Add(allocation.LotId) || !lots.TryGetValue(allocation.LotId, out var lot) ||
                lot.Material != order.Recipe.Input || allocation.Quantity <= 0 ||
                allocation.Quantity > lot.Reserved - held.GetValueOrDefault(lot.Id))
                throw Invalid("Заказ содержит недействительное резервирование.");
            held[lot.Id] = held.GetValueOrDefault(lot.Id) + allocation.Quantity;
            quantity += allocation.Quantity;
        }
        if (hasReservation && quantity != order.InputQuantity) throw Invalid("Резерв должен полностью покрывать расход партии.");
    }

    private static bool Unique(Guid id, HashSet<Guid> ids) => id != Guid.Empty && ids.Add(id);
    private static bool ValidDate(DateTime date, DateTime now) => date >= GameClock.Epoch && date <= now;
    private static bool ValidTotals(Dictionary<MaterialKind, long>? totals) => totals != null &&
        totals.All(pair => Enum.IsDefined(pair.Key) && pair.Value is >= 0 and <= MaxTotal);
    private static InvalidDataException Invalid(string message) => new("Текстильная промышленность. " + message);
}
