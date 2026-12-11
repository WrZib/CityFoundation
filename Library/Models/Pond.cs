namespace Library.Models;

public class Pond : NatureObject
{
    public double DepthMeters { get; set; }

    public double AreaSquareMeters { get; set; }

    public Pond()
    {
        Name = "Пруд";
    }
}
