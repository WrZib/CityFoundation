using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CityFoundation.Rendering;

/// <summary>
/// Вспомогательный класс для работы с материалами и 3D-моделями зданий.
/// Содержит методы для генерации визуальных эффектов (например, прозрачности).
/// </summary>
public static class BuildingMaterials
{
    /// <summary>
    /// Создает полупрозрачную копию 3D-группы (например, для режима строительства или предпросмотра).
    /// </summary>
    public static Model3DGroup Transparent(Model3DGroup source)
    {
        var result = new Model3DGroup();

        // Перебираем все 3D-модели (GeometryModel3D) в исходной группе
        foreach (GeometryModel3D geometry in source.Children)
        {
            // Получаем оригинальный материал и клонируем его кисть, чтобы изменить прозрачность
            // не затрагивая оригинальный объект, который может использоваться в других местах.
            var original = (DiffuseMaterial)geometry.Material;
            var brush = original.Brush.CloneCurrentValue();

            // Делаем кисть сильно полупрозрачной (18% непрозрачности)
            brush.Opacity = .18;

            // Замораживаем кисть. 
            brush.Freeze();

            // Создаем новый материал на основе прозрачной кисти и также замораживаем его
            var material = new DiffuseMaterial(brush);
            material.Freeze();

            // Создаем новую 3D-модель. 
            var model = new GeometryModel3D(geometry.Geometry, material)
            {
                BackMaterial = material,
                Transform = geometry.Transform
            };

            // Замораживаем модель для оптимизации рендеринга и добавляем в результирующую группу
            model.Freeze();
            result.Children.Add(model);
        }

        // Замораживаем итоговую группу и возвращаем её
        result.Freeze();
        return result;
    }
}