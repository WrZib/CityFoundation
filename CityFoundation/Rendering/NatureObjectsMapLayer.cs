
using System.Windows;
using System.Windows.Media;
using Library.Models;

namespace CityFoundation.Rendering;

public sealed class NatureObjectsMapLayer : FrameworkElement
{
    private readonly World world;
    private readonly double cellPixels;
    private readonly VisualCollection visuals;
    private readonly DrawingVisual drawing = new();

    public NatureObjectsMapLayer(World world, double cellPixels)
    {
        this.world = world;
        this.cellPixels = cellPixels;

        visuals = new VisualCollection(this);
        visuals.Add(drawing);

        Refresh();
    }

    protected override int VisualChildrenCount => visuals.Count;

    protected override Visual GetVisualChild(int index)
    {
        return visuals[index];
    }

    public void Refresh()
    {
        using var dc = drawing.RenderOpen();

        foreach (var park in world.Parks)
        {
            DrawArea(dc, park, Color.FromRgb(91, 145, 75));
        }

        foreach (var path in world.BicyclePaths)
        {
            DrawArea(dc, path, Color.FromRgb(205, 190, 135));
        }

        foreach (var greenery in world.GreeneryAreas)
        {
            DrawArea(dc, greenery, Color.FromRgb(65, 165, 95));
        }

        foreach (var pond in world.Ponds)
        {
            DrawArea(dc, pond, Color.FromRgb(65, 155, 205));
        }
    }

    private void DrawArea(
        DrawingContext dc,
        NatureObject obj,
        Color color)
    {
        double x = obj.X * cellPixels;
        double y = obj.Y * cellPixels;
        double width = obj.Width * cellPixels;
        double height = obj.Height * cellPixels;

        var brush = new SolidColorBrush(color);
        brush.Freeze();

        var pen = new Pen(
            new SolidColorBrush(Color.FromRgb(45, 65, 50)),
            0.08);

        pen.Freeze();

        dc.DrawRectangle(
            brush,
            pen,
            new Rect(x, y, width, height));
    }
}
