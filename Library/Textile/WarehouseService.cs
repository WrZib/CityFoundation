using Library.Models;

namespace Library.Textile;

/// <summary>Stock stays in its original lot while reserved, so a cancellation always has room to release it.</summary>
public static class WarehouseService
{
    internal const int LotLimit = 256;
    internal const int CapacityLimit = 100_000;

    public static int Available(Warehouse warehouse, MaterialKind material) =>
        warehouse.Lots.Where(l => l.Material == material).Sum(l => l.Quantity - l.Reserved);

    public static int Reserved(Warehouse warehouse, MaterialKind material) =>
        warehouse.Lots.Where(l => l.Material == material).Sum(l => l.Reserved);

    public static int Used(Warehouse warehouse, StorageKind storage) =>
        warehouse.Lots.Where(l => TextileCatalog.Material(l.Material).Storage == storage).Sum(l => l.Quantity);

    public static void SupplyRaw(World world, Guid buildingId, MaterialKind material, int quantity)
    {
        var factory = TextileFactoryService.Get(world, buildingId);
        if (TextileCatalog.Material(material).Storage != StorageKind.Raw)
            throw new ArgumentException("Упрощённая поставка доступна только для сырья.");
        if (quantity <= 0) throw new ArgumentException("Укажите положительное целое количество сырья.");
        if (!TryStore(world, factory.Warehouse, material, quantity))
            throw new InvalidOperationException("На складе сырья нет места для этой поставки.");
        TextileFactoryService.Record(world, factory, $"Поставка: {Describe(material, quantity)}.");
    }

    /// <summary>Frees storage for future orders. Reserved stock cannot be withdrawn.</summary>
    public static void Withdraw(World world, Guid buildingId, MaterialKind material, int quantity)
    {
        var factory = TextileFactoryService.Get(world, buildingId);
        var label = Describe(material, quantity);
        if (quantity <= 0) throw new ArgumentException("Укажите положительное целое количество для выдачи.");
        if (Available(factory.Warehouse, material) < quantity)
            throw new InvalidOperationException("Недостаточно свободного остатка. Зарезервированный материал занят заказом.");
        int remainder = quantity;
        foreach (var lot in factory.Warehouse.Lots.Where(l => l.Material == material))
        {
            int take = Math.Min(remainder, lot.Quantity - lot.Reserved);
            lot.Quantity -= take;
            remainder -= take;
            if (remainder == 0) break;
        }
        factory.Warehouse.Lots.RemoveAll(l => l.Quantity == 0);
        TextileFactoryService.Record(world, factory, $"Выдача со склада: {label}.");
    }

    internal static bool TryStore(World world, Warehouse warehouse, MaterialKind material, int quantity)
    {
        var storage = TextileCatalog.Material(material).Storage;
        if (warehouse.Lots.Count >= LotLimit || quantity > warehouse.Capacity(storage) - Used(warehouse, storage))
            return false;
        warehouse.Lots.Add(new StockLot { Id = world.City.NewId(), Material = material, Quantity = quantity, ReceivedAt = world.Clock.Now });
        return true;
    }

    internal static bool TryReserve(Warehouse warehouse, ProductionOrder order)
    {
        if (order.Batch.InputConsumed || order.Batch.Allocation.Count > 0) return true;
        int remainder = order.InputQuantity;
        if (Available(warehouse, order.Recipe.Input) < remainder) return false;
        foreach (var lot in warehouse.Lots.Where(l => l.Material == order.Recipe.Input && l.Reserved < l.Quantity))
        {
            int take = Math.Min(remainder, lot.Quantity - lot.Reserved);
            lot.Reserved += take;
            order.Batch.Allocation.Add(new(lot.Id, take));
            remainder -= take;
            if (remainder == 0) break;
        }
        return true;
    }

    internal static void ClearReservation(Warehouse warehouse, ProductionBatch batch, bool consume)
    {
        if (batch.Allocation.Count == 0) return;
        var lots = warehouse.Lots.ToDictionary(l => l.Id);
        foreach (var allocation in batch.Allocation)
        {
            var lot = lots[allocation.LotId];
            lot.Reserved -= allocation.Quantity;
            if (consume) lot.Quantity -= allocation.Quantity;
        }
        batch.Allocation.Clear();
        if (consume) warehouse.Lots.RemoveAll(l => l.Quantity == 0);
    }

    public static string Describe(MaterialKind material, long quantity)
    {
        var item = TextileCatalog.Material(material);
        return $"{item.Name} — {quantity} {item.Unit}";
    }
}
