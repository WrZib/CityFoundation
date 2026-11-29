using CityFoundation.ViewModels.Personnel;
using Library.Textile;

namespace CityFoundation.ViewModels.Textile;

public sealed class TextileFactoryCardViewModel : ModuleViewModel
{
    private readonly TextileFactoryService service = new();
    private bool exists, reading;
    private Guid? organizationId, workshopId, lineId, machineId, orderId;
    private (long Textile, long Personnel, long Roads, long Minute)? last;
    private IReadOnlyList<WorkshopRow> workshops = [];
    private IReadOnlyList<LineRow> lines = [];
    private IReadOnlyList<MachineRow> machines = [];
    private IReadOnlyList<OrderRow> orders = [];
    private IReadOnlyList<StockRow> stock = [];
    private IReadOnlyList<LotRow> lots = [];
    private IReadOnlyList<ProductRow> products = [];
    private IReadOnlyList<HistoryRow> history = [];

    public Guid BuildingId { get; }
    public string FactoryName { get; private set; } = "Текстильная фабрика";
    public string Summary { get; private set; } = "";
    public string ProductionSummary { get; private set; } = "";
    protected override bool ObjectExists => exists;
    public IReadOnlyList<WorkshopRow> Workshops => workshops;
    public IReadOnlyList<LineRow> Lines => lines;
    public IReadOnlyList<MachineRow> Machines => machines;
    public IReadOnlyList<OrderRow> Orders => orders;
    public IReadOnlyList<StockRow> Stock => stock;
    public IReadOnlyList<LotRow> Lots => lots;
    public IReadOnlyList<ProductRow> Products => products;
    public IReadOnlyList<HistoryRow> History => history;
    public IReadOnlyList<TextileMaterial> MaterialChoices => TextileCatalog.Materials;
    public IReadOnlyList<RecipeChoice> Recipes { get; } = TextileCatalog.Recipes.Select(r => new RecipeChoice(r.Code,
        $"{r.Name} · {WarehouseService.Describe(r.Input, r.InputPerBatch)} → {WarehouseService.Describe(r.Output, r.OutputPerBatch)} · труд {r.Operation.WorkPerBatch}")).ToArray();

    public string LineName { get; set; } = "";
    public string QuantityText { get; set; } = "10";
    public MaterialKind Material { get; set; } = MaterialKind.Cotton;
    public string RecipeCode { get; set; } = "cotton-yarn";
    public string UnitCountText { get; set; } = "1";
    public string PriorityText { get; set; } = "0";
    public RelayCommand EquipmentCommand { get; }
    public RelayCommand WarehouseCommand { get; }
    public RelayCommand OrderCommand { get; }
    public RelayCommand PersonnelCommand { get; }

    public Guid? WorkshopId { get => workshopId; set { workshopId = value; RefreshEquipmentSelection(); } }
    public Guid? LineId { get => lineId; set { lineId = value; RefreshEquipmentSelection(); } }
    public Guid? MachineId { get => machineId; set { machineId = value; if (!reading) EquipmentCommand.RaiseCanExecuteChanged(); } }
    public Guid? OrderId { get => orderId; set { orderId = value; if (!reading) NotifyOrder(); } }
    public OrderRow? CurrentOrder => orders.FirstOrDefault(o => o.Id == orderId);

    public TextileFactoryCardViewModel(MainViewModel city, Guid id, Action<Guid> personnel) : base(city)
    {
        BuildingId = id;
        EquipmentCommand = new(ExecuteEquipment, CanManageEquipment);
        WarehouseCommand = new(ExecuteWarehouse, _ => IsEditable);
        OrderCommand = new(ExecuteOrder, CanManageOrder);
        PersonnelCommand = new(() => personnel(organizationId!.Value), () => IsEditable && organizationId.HasValue);
        Refresh(true);
    }

    protected override void ReadSnapshot(bool force)
    {
        var stamp = (Context.City.Textile.Revision, Context.City.Personnel.Revision, Context.RoadNetwork.Revision,
            Context.Clock.ElapsedTicks / TimeSpan.TicksPerMinute);
        if (!force && stamp == last) return;
        last = stamp;
        var factory = TextileFactoryService.Find(Context, BuildingId);
        exists = factory != null;
        if (factory == null)
        {
            Summary = "Фабрика снесена или недоступна.";
            Notify(nameof(Summary));
            return;
        }

        var overview = TextileFactoryService.Describe(Context, BuildingId).Single();
        organizationId = overview.OrganizationId;
        FactoryName = overview.Name;
        Summary = $"Клетка {overview.Cell.X}, {overview.Cell.Y} · подъезд {(overview.HasRoad ? "подключён" : "отсутствует")} · " +
            $"{TextileFactoryListViewModel.FactoryState(overview)}\n" +
            $"Штат {overview.Seats} · трудоустроено {overview.Employed} ({overview.StaffingPercent:F0}%) · " +
            $"на смене {overview.Working.Values.Sum()} · {overview.LastMinuteWork} ед. труда за последнюю игровую минуту";
        ProductionSummary = $"Завершено заказов: {factory.Totals.CompletedOrders}";

        reading = true;
        try
        {
            var selectedWorkshop = workshopId;
            var selectedLine = lineId;
            var selectedMachine = machineId;
            var selectedOrder = orderId;
            SetRows(ref workshops, factory.Workshops.Select(w => new WorkshopRow(w.Id, TextileCatalog.WorkshopName(w.Stage), w.Enabled,
                PersonnelViewModel.RoleName(w.Role), overview.Working.GetValueOrDefault(w.Role),
                w.Enabled ? w.Lines.Where(l => l.Enabled).Sum(l => l.Machines.Count(m => m.Enabled)) : 0,
                w.LastMinuteWork)).ToArray(), nameof(Workshops));
            workshopId = workshops.Any(w => w.Id == selectedWorkshop) ? selectedWorkshop : workshops.FirstOrDefault()?.Id;
            ReadEquipment(factory, selectedLine, selectedMachine);
            SetRows(ref orders, factory.Orders.OrderBy(o => o.Terminal).ThenByDescending(o => o.Priority).ThenBy(o => o.CreatedAt)
                .ThenBy(o => o.Id).Select(OrderDisplay).ToArray(), nameof(Orders));
            orderId = orders.Any(o => o.Id == selectedOrder) ? selectedOrder : orders.FirstOrDefault()?.Id;

            var warehouse = factory.Warehouse;
            var used = Enum.GetValues<StorageKind>().ToDictionary(s => s, s => WarehouseService.Used(warehouse, s));
            SetRows(ref stock, TextileCatalog.Materials.Select(m => new StockRow(m.Name, m.Unit,
                WarehouseService.Available(warehouse, m.Kind), WarehouseService.Reserved(warehouse, m.Kind),
                $"{used[m.Storage]} / {warehouse.Capacity(m.Storage)} {m.Unit}")).ToArray(), nameof(Stock));
            SetRows(ref lots, warehouse.Lots.AsEnumerable().Reverse().Select(l => new LotRow(
                TextileCatalog.Material(l.Material).Name, l.ReceivedAt.ToString("dd.MM HH:mm"), l.Quantity,
                l.Reserved, TextileCatalog.Material(l.Material).Unit)).ToArray(), nameof(Lots));
            SetRows(ref products, TextileCatalog.Materials.Select(m => new ProductRow(m.Name, m.Unit,
                factory.Totals.Produced.GetValueOrDefault(m.Kind), factory.Totals.Consumed.GetValueOrDefault(m.Kind),
                factory.Totals.Lost.GetValueOrDefault(m.Kind))).ToArray(), nameof(Products));
            SetRows(ref history, factory.History.AsEnumerable().Reverse().Select(e => new HistoryRow(e.Date.ToString("dd.MM HH:mm"),
                e.Message)).ToArray(), nameof(History));
            Notify(nameof(FactoryName));
            Notify(nameof(Summary));
            Notify(nameof(ProductionSummary));
            Notify(nameof(WorkshopId));
            Notify(nameof(OrderId));
        }
        finally { reading = false; }
        NotifyOrder();
    }

    private void RefreshEquipmentSelection()
    {
        if (reading || !CanRead || !exists) return;
        var factory = TextileFactoryService.Find(Context, BuildingId);
        if (factory == null) return;
        reading = true;
        try { ReadEquipment(factory, lineId, machineId); }
        finally { reading = false; }
        EquipmentCommand.RaiseCanExecuteChanged();
    }

    private void ReadEquipment(TextileFactory factory, Guid? selectedLine, Guid? selectedMachine)
    {
        var workshop = factory.Workshops.FirstOrDefault(w => w.Id == workshopId);
        SetRows(ref lines, workshop?.Lines.Select(l => new LineRow(l.Id, l.Name, l.Enabled, l.Machines.Count)).ToArray()
            ?? [], nameof(Lines));
        lineId = lines.Any(l => l.Id == selectedLine) ? selectedLine : lines.FirstOrDefault()?.Id;
        var line = workshop?.Lines.FirstOrDefault(l => l.Id == lineId);
        SetRows(ref machines, line?.Machines.Select(m => new MachineRow(m.Id, MachineName(m.Kind), m.Enabled,
            workshop!.Enabled && line.Enabled && m.Enabled, m.WorkPerMinute)).ToArray() ?? [], nameof(Machines));
        machineId = machines.Any(m => m.Id == selectedMachine) ? selectedMachine : machines.FirstOrDefault()?.Id;
        Notify(nameof(LineId));
        Notify(nameof(MachineId));
    }

    private bool CanManageEquipment(object? operation) => IsEditable && ((operation as string) switch
    {
        "Workshop" or "AddLine" => workshopId.HasValue,
        "Line" or "AddMachine" => lineId.HasValue,
        "Machine" => machineId.HasValue,
        _ => false
    });

    private void ExecuteEquipment(object? operation)
    {
        var workshop = workshops.FirstOrDefault(w => w.Id == workshopId);
        var line = lines.FirstOrDefault(l => l.Id == lineId);
        var machine = machines.FirstOrDefault(m => m.Id == machineId);
        Run("Оборудование фабрики", () =>
        {
            switch (operation as string)
            {
                case "Workshop": service.SetWorkshopEnabled(Context, BuildingId, workshop!.Id, !workshop.Enabled); break;
                case "AddLine": service.AddLine(Context, BuildingId, workshop!.Id, LineName); break;
                case "Line": service.SetLineEnabled(Context, BuildingId, line!.Id, !line.Enabled); break;
                case "AddMachine": service.AddMachine(Context, BuildingId, line!.Id); break;
                case "Machine": service.SetMachineEnabled(Context, BuildingId, line!.Id, machine!.Id, !machine.Enabled); break;
            }
        });
    }

    private void ExecuteWarehouse(object? operation)
    {
        bool supply = (string?)operation == "Supply";
        Run(supply ? "Упрощённая поставка сырья" : "Выдача со склада", () =>
        {
            int quantity = Integer(QuantityText, "количество");
            if (supply) WarehouseService.SupplyRaw(Context, BuildingId, Material, quantity);
            else WarehouseService.Withdraw(Context, BuildingId, Material, quantity);
        });
    }

    private bool CanManageOrder(object? operation)
    {
        if (!IsEditable) return false;
        var order = CurrentOrder;
        return (operation as string) switch
        {
            "Create" => true,
            "Start" => order?.Status == OrderStatus.Draft,
            "Pause" => order?.CanPause == true,
            "Resume" => order?.Status == OrderStatus.Paused,
            "Cancel" => order is { Status: not (OrderStatus.Completed or OrderStatus.Cancelled) },
            _ => false
        };
    }

    private void ExecuteOrder(object? operation)
    {
        Guid? created = null;
        string title = (operation as string) switch
        {
            "Create" => "Создание заказа", "Start" => "Запуск заказа", "Pause" => "Приостановка заказа",
            "Resume" => "Возобновление заказа", _ => "Отмена заказа"
        };
        Run(title, () =>
        {
            switch (operation as string)
            {
                case "Create":
                    created = ProductionOrderService.Create(Context, BuildingId, RecipeCode, Integer(UnitCountText, "число партий"),
                        Integer(PriorityText, "приоритет")).Id;
                    break;
                case "Start": ProductionOrderService.Start(Context, BuildingId, orderId!.Value); break;
                case "Pause": ProductionOrderService.Pause(Context, BuildingId, orderId!.Value); break;
                case "Resume": ProductionOrderService.Resume(Context, BuildingId, orderId!.Value); break;
                case "Cancel": ProductionOrderService.Cancel(Context, BuildingId, orderId!.Value); break;
            }
        });
        if (created is Guid id)
        {
            OrderId = id;
            Notify(nameof(OrderId));
        }
    }

    private void NotifyOrder()
    {
        Notify(nameof(CurrentOrder));
        OrderCommand.RaiseCanExecuteChanged();
    }

    protected override void RefreshCommands()
    {
        EquipmentCommand.RaiseCanExecuteChanged();
        WarehouseCommand.RaiseCanExecuteChanged();
        OrderCommand.RaiseCanExecuteChanged();
        PersonnelCommand.RaiseCanExecuteChanged();
    }

    private static int Integer(string text, string name) => int.TryParse(text, out int number) ? number :
        throw new ArgumentException($"Поле «{name}» должно содержать целое число.");

    private static OrderRow OrderDisplay(ProductionOrder order) => new(order.Id, order.Recipe.Name,
        TextileCatalog.WorkshopName(order.Recipe.Operation.Stage), order.Units, order.Priority, order.Status, StatusText(order.Status),
        100.0 * order.Batch.WorkDone / order.RequiredWork, $"{order.Batch.WorkDone} / {order.RequiredWork} ед. труда",
        WarehouseService.Describe(order.Recipe.Output, order.ExpectedOutput),
        WarehouseService.Describe(order.Recipe.Input, order.InputQuantity), order.CanProcess);

    private static string StatusText(OrderStatus status) => status switch
    {
        OrderStatus.Draft => "Ожидает запуска", OrderStatus.Queued => "В очереди",
        OrderStatus.WaitingMaterials => "Не хватает материалов", OrderStatus.WaitingWorkers => "Нет свободных работников нужной роли",
        OrderStatus.WaitingEquipment => "Нет свободной линии или оборудование отключено", OrderStatus.Running => "Выполняется",
        OrderStatus.Paused => "Приостановлен", OrderStatus.WaitingStorage => "Выпуск ожидает места на складе",
        OrderStatus.Completed => "Выпуск оприходован", OrderStatus.Cancelled => "Отменён", _ => "—"
    };

    private static string MachineName(MachineKind machine) => machine switch
    {
        MachineKind.SpinningFrame => "Прядильный станок",
        MachineKind.Loom => "Ткацкий станок",
        _ => "Швейная машина"
    };
}

public sealed record WorkshopRow(Guid Id, string Name, bool Enabled, string Role, int Working, int Stations, int WorkRate);
public sealed record LineRow(Guid Id, string Name, bool Enabled, int Machines);
public sealed record MachineRow(Guid Id, string Name, bool Enabled, bool Available, int Rate);
public sealed record StockRow(string Material, string Unit, int Free, int Reserved, string Capacity);
public sealed record LotRow(string Material, string Received, int Quantity, int Reserved, string Unit);
public sealed record ProductRow(string Material, string Unit, long Produced, long Consumed, long Lost);
public sealed record HistoryRow(string Date, string Message);
public sealed record RecipeChoice(string Code, string Label);
public sealed record OrderRow(Guid Id, string Name, string Stage, int Units, int Priority, OrderStatus Status, string StatusLabel,
    double Progress, string Work, string Output, string Input, bool CanPause);
