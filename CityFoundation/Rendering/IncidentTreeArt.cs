using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using Library.Incidents;

namespace CityFoundation.Rendering;

internal static class IncidentTreeArt
{
    private static readonly ConditionalWeakTable<DrawingVisual, List<(TornadoTree Tree, Matrix Inverse, Rect Bounds)>> Hits = new();

    // Удаляет старые области выбора перед перерисовкой деревьев.
    internal static void Clear(DrawingVisual visual) => Hits.Remove(visual);

    // Запоминает положение и границы рисунка, чтобы по щелчку найти конкретное дерево.
    internal static void Register(DrawingVisual visual, TornadoTree tree, Matrix transform, Rect bounds)
    {
        transform.Invert();
        Hits.GetOrCreateValue(visual).Add((tree, transform, bounds));
    }

    // Ищет лежащее дерево под указателем, начиная с последнего нарисованного.
    internal static TornadoTree? Pick(DrawingVisual visual, Point point)
    {
        if (!Hits.TryGetValue(visual, out var hits)) return null;
        for (int i = hits.Count - 1; i >= 0; i--)
        {
            var hit = hits[i];
            if (hit.Bounds.Contains(hit.Inverse.Transform(point))) return hit.Tree;
        }
        return null;
    }

    // Возвращает преобразование для стоящего дерева или укладывает рисунок в направлении падения.
    internal static Matrix SpriteTransform(int? direction)
    {
        if (direction is not { } fall) return IsometricProjection.UprightMatrix;
        double angle = fall * Math.PI / 4;
        double dx = Math.Cos(angle), dy = Math.Sin(angle);
        return new(dy, -dx, -dx, -dy, 0, 0);
    }
}
