using System.Windows;
using System.Windows.Media;

namespace CityFoundation.Rendering;

/// <summary>Presentation only. Simulation, construction and saved positions remain ordinary X/Y.</summary>
public static class IsometricProjection
{
    public const double Horizontal = .8660254037844386;
    public const double Vertical = .5;
    public static Point Vector(double x, double y, double elevation = 0) =>
        new((x - y) * Horizontal, (x + y) * Vertical - elevation);
    public static Matrix GroundMatrix(double worldHeight) => new(Horizontal, Vertical, -Horizontal, Vertical, worldHeight * Horizontal, 0);
    public static Matrix UprightMatrix
    {
        get { var matrix = GroundMatrix(0); matrix.Invert(); return matrix; }
    }
    public static Size Extent(double width, double height) => new((width + height) * Horizontal, (width + height) * Vertical);
}
