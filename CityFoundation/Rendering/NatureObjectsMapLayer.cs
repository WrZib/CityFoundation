
using System.Windows;
using System.Windows.Media;
using Library.Incidents;
using Library.Models;

namespace CityFoundation.Rendering;

public sealed class NatureObjectsMapLayer : FrameworkElement
{
    private static readonly Brush BareSoil = new SolidColorBrush(Color.FromRgb(158, 118, 80));
    private readonly World world;
    private readonly double cellPixels;
    private readonly VisualCollection visuals;
    private readonly DrawingVisual drawing = new();
    private readonly Drawing[] trees;
    private long drawnTreeFallRevision;

    public NatureObjectsMapLayer(World world, double cellPixels)
    {
        this.world = world;
        this.cellPixels = cellPixels;
        trees = Enumerable.Range(0, 3).Select(i => StylizedArt.Tree(i, cellPixels)).ToArray();

        visuals = new VisualCollection(this);
        visuals.Add(drawing);

        Refresh();
    }

    protected override int VisualChildrenCount => visuals.Count;
    internal TornadoTree? PickTornadoTree(Point point) => IncidentTreeArt.Pick(drawing, point);

    protected override Visual GetVisualChild(int index)
    {
        return visuals[index];
    }

    public void Refresh()
    {
        drawnTreeFallRevision = world.City.Incidents.TreeFallRevision;
        using var dc = drawing.RenderOpen();

        foreach (var park in world.Parks)
        {
            DrawArea(dc, park, Color.FromRgb(91, 145, 75));
        }

        foreach (var path in world.BicyclePaths)
        {
            DrawBicyclePath(dc, path);
        }

        foreach (var greenery in world.GreeneryAreas)
        {
            DrawArea(dc, greenery, Color.FromRgb(65, 165, 95));
        }

        foreach (var pond in world.Ponds)
        {
            DrawArea(dc, pond, Color.FromRgb(65, 155, 205));
        }
        IncidentTreeArt.Clear(drawing);
        foreach (var tree in world.PlacedTrees.OrderBy(tree => tree.X + tree.Y))
        {
            if ((uint)tree.Type >= trees.Length) continue;
            var matrix = IncidentTreeArt.SpriteTransform(tree.FallDirection);
            matrix.Translate((tree.X + .5) * cellPixels, (tree.Y + .5) * cellPixels);
            if (tree.IsFallen)
                IncidentTreeArt.Register(drawing, new(new(tree.X, tree.Y), tree.Type, tree.Id), matrix, trees[(int)tree.Type].Bounds);
            dc.PushTransform(new MatrixTransform(matrix));
            dc.DrawDrawing(trees[(int)tree.Type]);
            dc.Pop();
        }
    }

    internal void RefreshFallenTrees()
    {
        if (drawnTreeFallRevision != world.City.Incidents.TreeFallRevision) Refresh();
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
        if (obj is Park or Greenery)
            for (int cx = obj.X; cx < obj.X + obj.Width; cx++)
                for (int cy = obj.Y; cy < obj.Y + obj.Height; cy++)
                    if (world.City.Incidents.BareGround.Contains(new(cx, cy)))
                        dc.DrawRectangle(BareSoil, null, new Rect(cx * cellPixels, cy * cellPixels, cellPixels, cellPixels));
    }
    private void DrawBicyclePath(DrawingContext dc, NatureObject path)
    {
        double x = path.X * cellPixels;
        double y = path.Y * cellPixels;
        double width = path.Width * cellPixels;
        double height = path.Height * cellPixels;

        var rect = new Rect(x, y, width, height);

        // Тёмная окантовка
        var borderBrush = new SolidColorBrush(Color.FromRgb(65, 55, 50));
        borderBrush.Freeze();

        dc.DrawRectangle(borderBrush, null, rect);

        // Красно-оранжевое покрытие
        double inset = cellPixels * 0.07;

        var surfaceRect = new Rect(
            x + inset,
            y + inset,
            Math.Max(0, width - inset * 2),
            Math.Max(0, height - inset * 2));

        var surfaceBrush = new SolidColorBrush(Color.FromRgb(210, 75, 48));
        surfaceBrush.Freeze();

        dc.DrawRectangle(surfaceBrush, null, surfaceRect);

        // Светлая прерывистая линия по центру
        var linePen = new Pen(
            new SolidColorBrush(Color.FromRgb(255, 220, 185)),
            Math.Max(0.5, cellPixels * 0.045));

        linePen.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
        linePen.Freeze();

        if (width >= height)
        {
            double centerY = y + height / 2;

            dc.DrawLine(
                linePen,
                new Point(x + inset, centerY),
                new Point(x + width - inset, centerY));
        }
        else
        {
            double centerX = x + width / 2;

            dc.DrawLine(
                linePen,
                new Point(centerX, y + inset),
                new Point(centerX, y + height - inset));
        }
    }
}
