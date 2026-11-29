using Library.Models;

namespace Library.Textile;

/// <summary>Controls the saved state and accounting of a production order.</summary>
public static class ProductionOrderService
{
    internal const int MaxUnits = 200;
    internal const int ActiveLimit = 25;
    internal const int TerminalLimit = 40;
    internal const int MaxPriority = 9;

    public static ProductionOrder Create(World world, Guid buildingId, string recipeCode, int units, int priority = 0)
    {
        var factory = TextileFactoryService.Get(world, buildingId);
        var recipe = TextileCatalog.Recipes.FirstOrDefault(r => r.Code == recipeCode) ??
            throw new ArgumentException("Выберите известную технологическую карту.");
        if (units is < 1 or > MaxUnits || priority is < 0 or > MaxPriority)
            throw new ArgumentException($"Число партий должно быть от 1 до {MaxUnits}, приоритет от 0 до {MaxPriority}.");
        if (factory.Orders.Count(o => !o.Terminal) >= ActiveLimit)
            throw new InvalidOperationException("Слишком много незавершённых заказов.");
        if (recipe.InputPerBatch * units > factory.Warehouse.Capacity(TextileCatalog.Material(recipe.Input).Storage) ||
            recipe.OutputPerBatch * units > factory.Warehouse.Capacity(TextileCatalog.Material(recipe.Output).Storage))
            throw new InvalidOperationException("Объём одной операции не помещается на соответствующем складе.");

        var order = new ProductionOrder
        {
            Id = world.City.NewId(), CreatedAt = world.Clock.Now, Recipe = recipe, Units = units, Priority = priority,
            Batch = new ProductionBatch { Id = world.City.NewId() }
        };
        factory.Orders.Add(order);
        TextileFactoryService.Record(world, factory, $"Создан заказ «{recipe.Name}», партий: {units}.");
        return order;
    }

    public static void Start(World world, Guid buildingId, Guid orderId) =>
        Transition(world, buildingId, orderId, o => o.Status == OrderStatus.Draft, OrderStatus.Queued, "поставлен в очередь");

    public static void Pause(World world, Guid buildingId, Guid orderId) =>
        Transition(world, buildingId, orderId, o => o.CanProcess, OrderStatus.Paused, "приостановлен");

    public static void Resume(World world, Guid buildingId, Guid orderId) =>
        Transition(world, buildingId, orderId, o => o.Status == OrderStatus.Paused, OrderStatus.Queued, "возобновлён");

    private static void Transition(World world, Guid buildingId, Guid orderId, Predicate<ProductionOrder> allowed,
        OrderStatus next, string message)
    {
        var factory = TextileFactoryService.Get(world, buildingId);
        var order = Get(factory, orderId);
        if (!allowed(order)) throw new InvalidOperationException("Команда недоступна для текущего состояния заказа.");
        order.Status = next;
        TextileFactoryService.Record(world, factory, $"Заказ «{order.Recipe.Name}» {message}.");
    }

    public static void Cancel(World world, Guid buildingId, Guid orderId)
    {
        var factory = TextileFactoryService.Get(world, buildingId);
        var order = Get(factory, orderId);
        if (order.Status == OrderStatus.Cancelled) return;
        if (order.Status == OrderStatus.Completed)
            throw new InvalidOperationException("Завершённый заказ уже оприходован.");
        WarehouseService.ClearReservation(factory.Warehouse, order.Batch, false);
        if (order.Batch.InputConsumed)
            AddTotal(factory.Totals.Lost, order.Recipe.Input, order.InputQuantity);
        order.Status = OrderStatus.Cancelled;
        order.FinishedAt = world.Clock.Now;
        string outcome = order.Batch.InputConsumed
            ? $"Потери: {WarehouseService.Describe(order.Recipe.Input, order.InputQuantity)}."
            : "Неиспользованный резерв освобождён.";
        TextileFactoryService.Record(world, factory, $"Заказ «{order.Recipe.Name}» отменён. {outcome}");
        TrimTerminalOrders(factory);
    }

    internal static bool TryPostOutput(World world, TextileFactory factory, ProductionOrder order)
    {
        if (!WarehouseService.TryStore(world, factory.Warehouse, order.Recipe.Output, order.ExpectedOutput))
            return false;

        order.Batch.PostedOutput = order.ExpectedOutput;
        order.Status = OrderStatus.Completed;
        order.FinishedAt = world.Clock.Now;
        AddTotal(factory.Totals.Produced, order.Recipe.Output, order.Batch.PostedOutput);
        factory.Totals.CompletedOrders++;
        string output = WarehouseService.Describe(order.Recipe.Output, order.Batch.PostedOutput);
        TextileFactoryService.Record(world, factory, $"Заказ завершён: {output}.");
        var building = world.City.Buildings.First(b => b.Id == factory.BuildingId);
        world.City.Log(world.Clock.Now, $"{building.Name}. Выпуск: {output}.");
        return true;
    }

    internal static void TrimTerminalOrders(TextileFactory factory)
    {
        var obsolete = factory.Orders.Where(o => o.Terminal)
            .OrderByDescending(o => o.FinishedAt).ThenByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip(TerminalLimit).Select(o => o.Id).ToHashSet();
        if (obsolete.Count > 0) factory.Orders.RemoveAll(o => obsolete.Contains(o.Id));
    }

    internal static void AddTotal(Dictionary<MaterialKind, long> totals, MaterialKind kind, int quantity) =>
        totals[kind] = checked(totals.GetValueOrDefault(kind) + quantity);

    private static ProductionOrder Get(TextileFactory factory, Guid orderId) =>
        factory.Orders.FirstOrDefault(o => o.Id == orderId) ?? throw new InvalidOperationException("Выберите доступный заказ.");
}
