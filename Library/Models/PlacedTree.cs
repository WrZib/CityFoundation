namespace Library.Models;

public class PlacedTree : NatureObject
{
    public TreeModelType Type { get; set; }

    public PlacedTree()
    {
        Name = "Дерево";
        Width = 1;
        Height = 1;
    }
}