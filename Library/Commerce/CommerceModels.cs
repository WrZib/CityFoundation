using Library.Models;

namespace Library.Commerce;

//виды коммерческих объектов
public enum CommerceType { Shop, Cafe, GasStation }

//товар или услуга, которую продаёт коммерческая точка
public sealed record CommerceProduct(string Name, string Unit, double Price, double PurchasePrice, double UnitsPerCustomer);

//характеристики одного вида коммерческой точки
public sealed record CommerceProfile(CommerceType Type, string Title, CommerceProduct Product, double StockCapacity,
    double BaseCustomersPerHour, int RequiredStaff, decimal BuildCost, decimal HourlyExpense);

//построенная коммерческая точка
public sealed class CommercialFacility
{
    public Guid Id { get; set; }
    public Guid BuildingId { get; set; }
    public CommerceType Type { get; set; }
    public double Stock { get; set; }
    public double StockCapacity { get; set; }
    public double Revenue { get; set; }
    public double Expenses { get; set; }
    public int CustomersServed { get; set; }
    public bool Enabled { get; set; } = true;
}

//запись о продаже или закупке товара
public sealed class CommerceTransaction
{
    public DateTime Date { get; set; }
    public Guid FacilityId { get; set; }
    public string Kind { get; set; } = "";
    public double Amount { get; set; }
    public string Description { get; set; } = "";
}

//краткие данные точки для интерфейса и отчётов
public sealed record CommerceFacilitySummary(Guid BuildingId, string Name, CommerceType Type, string TypeTitle, RoadCell Cell,
    double Stock, double StockCapacity, double Revenue, double Expenses, int CustomersServed, bool Enabled, int Workers);
