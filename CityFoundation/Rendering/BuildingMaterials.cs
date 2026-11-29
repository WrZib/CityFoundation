using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CityFoundation.Rendering;

public static class BuildingMaterials
{
    /// <summary>Share immutable meshes and replace only materials for construction mode.</summary>
    public static Model3DGroup Transparent(Model3DGroup source)
    {
        var result = new Model3DGroup();
        foreach (GeometryModel3D geometry in source.Children)
        {
            var original = (DiffuseMaterial)geometry.Material;
            var brush = original.Brush.CloneCurrentValue(); brush.Opacity = .18; brush.Freeze();
            var material = new DiffuseMaterial(brush); material.Freeze();
            var model = new GeometryModel3D(geometry.Geometry, material) { BackMaterial = material, Transform = geometry.Transform };
            model.Freeze(); result.Children.Add(model);
        }
        result.Freeze(); return result;
    }
}
