using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CityFoundation.Rendering;

internal static class WoodworkingBuildingModel
{
    internal const double HalfWidth = .46;
    internal const double HalfDepth = .44;

    // Собирает объёмную модель комплекса из общей схемы здания и двора.
    internal static Model3DGroup Create()
    {
        var mesh = new MeshPrimitives();
        Build(mesh.Box, (color, points) =>
        {
            if (points.Length == 3) mesh.Triangle(points[0], points[1], points[2], color);
            else mesh.Quad(points[0], points[1], points[2], points[3], color);
        });
        return mesh.Finish();
    }

    // Рисует ту же схему как изометрический спрайт для плоского режима карты.
    internal static Drawing CreateSprite(double unit)
    {
        var sprite = new DrawingGroup();
        using (var context = sprite.Open())
        {
            context.PushTransform(new MatrixTransform(IsometricProjection.UprightMatrix));
            context.PushTransform(new ScaleTransform(unit, unit));
            Build(Box, Polygon);
            context.Pop();
            context.Pop();

            // Рисует три видимые стороны прямоугольного объёма с нужными оттенками.
            void Box(double x0, double z0, double x1, double z1, double low, double high, Color wall, Color top)
            {
                Polygon(wall, new(x0, low, z1), new(x0, high, z1), new(x1, high, z1), new(x1, low, z1));
                Polygon(MeshPrimitives.Shade(wall, .75), new(x1, low, z0), new(x1, low, z1),
                    new(x1, high, z1), new(x1, high, z0));
                Polygon(top, new(x0, high, z0), new(x1, high, z0), new(x1, high, z1), new(x0, high, z1));
            }

            // Переводит точки грани на плоскость и рисует из них цветную фигуру.
            void Polygon(Color color, params Point3D[] points)
            {
                // Переводит трёхмерную точку в координаты изометрического рисунка.
                static Point Project(Point3D point) => IsometricProjection.Vector(point.X, point.Z, point.Y);
                var geometry = new StreamGeometry();
                using (var shape = geometry.Open())
                {
                    shape.BeginFigure(Project(points[0]), true, true);
                    for (int i = 1; i < points.Length; i++)
                        shape.LineTo(Project(points[i]), true, false);
                }
                geometry.Freeze();
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                context.DrawGeometry(brush, null, geometry);
            }
        }
        sprite.Freeze();
        return sprite;
    }

    private delegate void Box(double x0, double z0, double x1, double z1, double low, double high, Color wall, Color top);
    private delegate void Face(Color color, params Point3D[] points);

    // Задаёт расположение и размеры стен, крыши, ворот, досок и брёвен для обоих режимов карты.
    private static void Build(Box box, Face face)
    {
        var yard = Color.FromRgb(172, 161, 136);
        var wall = Color.FromRgb(188, 155, 112);
        var roof = Color.FromRgb(77, 111, 102);
        var gate = Color.FromRgb(76, 62, 50);
        var bark = Color.FromRgb(111, 74, 47);
        var cut = Color.FromRgb(202, 151, 92);
        var boards = Color.FromRgb(211, 165, 101);

        const double ground = .025, eave = .302, ridge = .417;
        const double wallLeft = -.375, wallRight = .185, ridgeX = -.095;
        const double wallBack = -.364, wallFront = .063;
        const double roofBack = -.393, roofFront = .090;

        box(-HalfWidth, -HalfDepth, HalfWidth, HalfDepth, 0, ground, MeshPrimitives.Shade(yard, .87), yard);
        face(MeshPrimitives.Shade(wall, .86), new(wallLeft, eave, wallBack),
            new(wallRight, eave, wallBack), new(ridgeX, ridge, wallBack));
        box(wallLeft, wallBack, wallRight, wallFront, ground, eave, wall, wall);
        face(wall, new(wallLeft, eave, wallFront), new(ridgeX, ridge, wallFront), new(wallRight, eave, wallFront));
        face(MeshPrimitives.Shade(roof, .85), new(wallLeft, eave, roofBack), new(ridgeX, ridge, roofBack),
            new(ridgeX, ridge, roofFront), new(wallLeft, eave, roofFront));
        face(roof, new(ridgeX, ridge, roofBack), new(wallRight, eave, roofBack),
            new(wallRight, eave, roofFront), new(ridgeX, ridge, roofFront));

        FrontFace(gate, -.229, .039, ground, .237, wallFront + .001);

        box(-.365, .220, -.170, .355, ground, .049, boards, boards);
        box(-.351, .225, -.157, .350, .049, .074, boards, MeshPrimitives.Shade(boards, 1.09));

        // One rectangular beam per log, stacked three, two, then one.
        const double logSize = .067, stackCenter = .273;
        for (int row = 0; row < 3; row++)
        {
            int count = 3 - row;
            double bottom = ground + row * logSize;
            double front = .367 - row * .008;
            for (int index = 0; index < count; index++)
            {
                double left = stackCenter + (index - count / 2.0) * logSize;
                box(left, front - .203, left + logSize, front, bottom, bottom + logSize,
                    bark, MeshPrimitives.Shade(bark, 1.16));
                const double rim = .006;
                FrontFace(cut, left + rim, left + logSize - rim, bottom + rim,
                    bottom + logSize - rim, front + .001);
            }
        }

        // Добавляет прямоугольную деталь на фасаде или светлый торец бревна.
        void FrontFace(Color color, double left, double right, double bottom, double top, double z) =>
            face(color, new(left, bottom, z), new(left, top, z), new(right, top, z), new(right, bottom, z));
    }
}
