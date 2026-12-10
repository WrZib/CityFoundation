using Library.Models;

namespace Library.Construction;

public enum RoadFailure
{
    None,
    OutsideWorld,
    Water,
    Mountains,
    Slope,
    UnavailableTerrain,
    Building,
    Spacing,
    Highway,
    NoChange,
    NoRoad,
    InsufficientFunds
}
public sealed record RoadPlacementFailure(RoadFailure Code, RoadCell Cell, string Message);
public sealed record RoadEditResult(int ChangedCells, int RequestedCells, RoadPlacementFailure? Failure = null)
{
    public bool HasChanges => ChangedCells > 0;
    public bool IsPartial => HasChanges && Failure != null;
    public string Message => Failure is null ? "" : $"{Failure.Message} Клетка: ({Failure.Cell.X}, {Failure.Cell.Y}).";
}
