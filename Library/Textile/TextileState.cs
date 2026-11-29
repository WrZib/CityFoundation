using System.Text.Json.Serialization;
using Library.Personnel;

namespace Library.Textile;

public sealed class TextileState
{
    public List<TextileFactory> Factories { get; set; } = new();
    public long LastProcessedMinute { get; set; }

    [JsonIgnore] public long Revision { get; private set; }
    internal void Touch() => Revision++;
}

/// <summary>An industrial extension of a city workplace. Its workforce is maintained by PersonnelService.</summary>
public sealed class TextileFactory
{
    public Guid BuildingId { get; set; }
    public Warehouse Warehouse { get; set; } = new();
    public List<TextileWorkshop> Workshops { get; set; } = new();
    public List<ProductionOrder> Orders { get; set; } = new();
    public TextileTotals Totals { get; set; } = new();
    public List<ProductionEvent> History { get; set; } = new();

    [JsonIgnore] public int LastMinuteWork => Workshops.Sum(w => w.LastMinuteWork);
}

public enum TextileStage { Spinning, Weaving, Sewing }
public enum MachineKind { SpinningFrame, Loom, SewingMachine }

/// <summary>A textile department that determines which equipment and professional role can be used.</summary>
public sealed class TextileWorkshop
{
    public Guid Id { get; set; }
    public TextileStage Stage { get; set; }
    public bool Enabled { get; set; } = true;
    public int LastMinuteWork { get; set; }
    public List<ProductionLine> Lines { get; set; } = new();

    [JsonIgnore] public JobRole Role => TextileCatalog.Role(Stage);
}

/// <summary>A line can process one order per minute. Its machines run in parallel.</summary>
public sealed class ProductionLine
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public List<TextileMachine> Machines { get; set; } = new();
}

/// <summary>One enabled machine can be operated by one qualified worker per minute.</summary>
public sealed class TextileMachine
{
    public Guid Id { get; set; }
    public MachineKind Kind { get; set; }
    public int WorkPerMinute { get; set; } = 2;
    public bool Enabled { get; set; } = true;
}

public enum MaterialKind { Cotton, Wool, SyntheticFiber, Yarn, Fabric, TShirt, Shirt, Trousers, Towel }
public enum StorageKind { Raw, Yarn, Fabric, Products }

/// <summary>Defines a distinct material, its storage category and its measurement unit.</summary>
public sealed record TextileMaterial(MaterialKind Kind, string Name, string Unit, StorageKind Storage);

/// <summary>Uses separate capacities so unlike units are never added together.</summary>
public sealed class Warehouse
{
    public int RawCapacity { get; set; } = 1_000;
    public int YarnCapacity { get; set; } = 500;
    public int FabricCapacity { get; set; } = 750;
    public int ProductCapacity { get; set; } = 1_000;
    public List<StockLot> Lots { get; set; } = new();

    public int Capacity(StorageKind storage) => storage switch
    {
        StorageKind.Raw => RawCapacity,
        StorageKind.Yarn => YarnCapacity,
        StorageKind.Fabric => FabricCapacity,
        StorageKind.Products => ProductCapacity,
        _ => throw new ArgumentOutOfRangeException(nameof(storage))
    };
}

/// <summary>Stock receipt tracked by date, quantity and the portion held for orders.</summary>
public sealed class StockLot
{
    public Guid Id { get; set; }
    public MaterialKind Material { get; set; }
    public DateTime ReceivedAt { get; set; }
    public int Quantity { get; set; }
    public int Reserved { get; set; }
}

/// <summary>Defines the qualified operator, station and workload for a production operation.</summary>
public sealed record ProcessOperation(TextileStage Stage, MachineKind Machine, JobRole Role, int WorkPerBatch);

/// <summary>Maps a material and workload to one batch of yarn, fabric or finished textiles.</summary>
public sealed record ProcessRecipe(string Code, string Name, MaterialKind Input, int InputPerBatch, MaterialKind Output,
    int OutputPerBatch, ProcessOperation Operation);

public enum OrderStatus { Draft, Queued, WaitingMaterials, WaitingWorkers, WaitingEquipment, Running, Paused, WaitingStorage, Completed, Cancelled }

/// <summary>An order captures its recipe and queued quantity so an in-progress batch can resume after loading.</summary>
public sealed class ProductionOrder
{
    public Guid Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public ProcessRecipe Recipe { get; set; } = null!;
    public int Units { get; set; }
    public int Priority { get; set; }
    public OrderStatus Status { get; set; }
    public ProductionBatch Batch { get; set; } = new();

    [JsonIgnore] public int InputQuantity => Recipe.InputPerBatch * Units;
    [JsonIgnore] public int ExpectedOutput => Recipe.OutputPerBatch * Units;
    [JsonIgnore] public int RequiredWork => Recipe.Operation.WorkPerBatch * Units;
    [JsonIgnore] public bool Terminal => Status is OrderStatus.Completed or OrderStatus.Cancelled;
    [JsonIgnore] public bool CanProcess => !Terminal && Status is not (OrderStatus.Draft or OrderStatus.Paused);
}

/// <summary>A consolidated production lot for one order, including the receipt-once state.</summary>
public sealed class ProductionBatch
{
    public Guid Id { get; set; }
    public List<StockAllocation> Allocation { get; set; } = new();
    public bool InputConsumed { get; set; }
    public Guid? LastLineId { get; set; }
    public int WorkDone { get; set; }
    public int PostedOutput { get; set; }
}

public sealed record StockAllocation(Guid LotId, int Quantity);

/// <summary>Lifetime accounting remains available after old terminal orders are removed.</summary>
public sealed class TextileTotals
{
    public Dictionary<MaterialKind, long> Consumed { get; set; } = new();
    public Dictionary<MaterialKind, long> Produced { get; set; } = new();
    public Dictionary<MaterialKind, long> Lost { get; set; } = new();
    public long CompletedOrders { get; set; }
}

public sealed record ProductionEvent(DateTime Date, string Message);
