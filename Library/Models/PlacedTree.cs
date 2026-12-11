namespace Library.Models;

public class PlacedTree : NatureObject
{
    public TreeModelType Type { get; set; }
    // Eight compass directions, starting at positive X and stepping by 45 degrees.
    public int? FallDirection { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool IsFallen => FallDirection.HasValue;

    public PlacedTree()
    {
        Name = "Дерево";
        Width = 1;
        Height = 1;
    }
}
