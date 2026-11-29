using System.Windows;
using Library.Models;

namespace CityFoundation.Rendering;

public sealed class BuildingSelectionCycle
{
    private RoadCell[] previous = Array.Empty<RoadCell>();
    private Point point;
    private int index = -1;
    public RoadCell? Next(Point screen, IReadOnlyList<RoadCell> candidates)
    {
        if (candidates.Count == 0) { Reset(); return null; }
        bool same = (screen - point).Length <= 4 && previous.SequenceEqual(candidates);
        index = same ? (index + 1) % candidates.Count : 0;
        previous = candidates.ToArray(); point = screen;
        return candidates[index];
    }
    public void Reset() { previous = Array.Empty<RoadCell>(); index = -1; }
}
