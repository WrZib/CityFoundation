namespace Library.Models;

public enum ResourceType : byte
{
    // Коды записываются в сохранения. Удаление ресурса не должно сдвигать номера остальных.
    None = 0,
    Water = 1,
    Stone = 2,
    Iron = 3,
    Copper = 4,
    Oil = 5,
    Gas = 6,
    Coal = 7,
    Wood = 8
}
