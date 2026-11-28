using System.Windows;
using System.Windows.Media;

namespace CityFoundation.Rendering;

/// <summary>Roads and buildable cells are retained in two drawings, rather than thousands of Image and Rectangle controls.</summary>
public sealed class RoadMapLayer : FrameworkElement
{
    private readonly VisualCollection visuals;
    private readonly DrawingVisual grid = new(), roads = new();
    public RoadMapLayer() => visuals = new VisualCollection(this) { grid, roads };
    protected override int VisualChildrenCount => visuals.Count;
    protected override Visual GetVisualChild(int index) => visuals[index];
    public void SetDrawings(Drawing roadDrawing, Drawing gridDrawing)
    {
        using (var dc = roads.RenderOpen()) dc.DrawDrawing(roadDrawing);
        using (var dc = grid.RenderOpen()) dc.DrawDrawing(gridDrawing);
    }
    public void ShowGrid(bool show) => grid.Opacity = show ? 1 : 0;
}
