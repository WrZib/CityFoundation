
namespace Library.Models;

public class Park : NatureObject
{
    public int TreeCount { get; set; }

    public int BenchCount { get; set; }

    public Park()
    {
        Name = "Парк";
    }
}
