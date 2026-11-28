using System.Windows;
using System.Windows.Media;

namespace CityFoundation.Rendering;

/// <summary>Roads and buildable cells are retained in two drawings, rather than thousands of Image and Rectangle controls.</summary>
public sealed class RoadMapLayer : FrameworkElement
{
    private readonly VisualCollection visuals;
    private readonly DrawingVisual grid = new(), roads = new(), hover = new();
    private Library.Models.RoadCell? hovered;
    private bool wasBlocked;
    public RoadMapLayer() => visuals = new VisualCollection(this) { grid, roads, hover };
    protected override int VisualChildrenCount => visuals.Count;
    protected override Visual GetVisualChild(int index) => visuals[index];
    public void SetDrawings(Drawing roadDrawing, Drawing gridDrawing)
    {
        using (var dc = roads.RenderOpen()) dc.DrawDrawing(roadDrawing);
        using (var dc = grid.RenderOpen()) dc.DrawDrawing(gridDrawing);
    }
    public void ShowGrid(bool show) => grid.Opacity = show ? 1 : 0;
    public void SetHover(Library.Models.RoadCell? cell, double pixels, bool blocked = false)
    {
        if (hovered == cell && wasBlocked == blocked) return;
        hovered = cell; wasBlocked = blocked;
        using var dc = hover.RenderOpen();
        if (cell is not { } value) return;
        var color = blocked ? Color.FromRgb(223, 123, 99) : Color.FromRgb(240, 226, 172);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(45, color.R, color.G, color.B)), new Pen(new SolidColorBrush(color), .07),
            new Rect(value.X * pixels, value.Y * pixels, pixels, pixels));
    }
}
