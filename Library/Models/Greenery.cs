namespace Library.Models;

public class Greenery : NatureObject
{
    public int TreeCount { get; set; }

    public int BushCount { get; set; }

    public int FlowerCount { get; set; }

    public Greenery()
    {
        Name = "Озеленение";
    }
}
