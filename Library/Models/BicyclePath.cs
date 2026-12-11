
namespace Library.Models;

public class BicyclePath : NatureObject
{
    public int LengthCells { get; set; }

    public int WidthCells { get; set; } = 1;

    public bool IsHorizontal { get; set; } = true;

    public BicyclePath()
    {
        Name = "Велодорожка";
    }
}
