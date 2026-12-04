using System;
using System.Collections.Generic;
using Library.Models;

namespace Library.Mining;

/// <summary>
/// Городской склад добытых ресурсов с контролем емкости.
/// </summary>
public class ResourceStorage
{
    private readonly Dictionary<ResourceType, double> _stocks = new();
    public double MaxCapacity { get; set; } = 10000;

    public double GetCurrentStock(ResourceType type) =>
        _stocks.TryGetValue(type, out var amount) ? amount : 0;

    public bool AddResource(ResourceType type, double amount)
    {
        double totalUsed = 0;
        foreach (var stock in _stocks) totalUsed += stock.Value;

        if (totalUsed + amount > MaxCapacity) return false;

        if (_stocks.ContainsKey(type))
            _stocks[type] += amount;
        else
            _stocks[type] = amount;
        return true;
    }

    public void RemoveResource(ResourceType type, double amount)
    {
        if (!_stocks.ContainsKey(type)) return;
        _stocks[type] = Math.Max(0, _stocks[type] - amount);
    }

    public Dictionary<ResourceType, double> GetAllStocks() =>
        new Dictionary<ResourceType, double>(_stocks);
}