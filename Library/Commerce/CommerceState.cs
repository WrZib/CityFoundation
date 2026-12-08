namespace Library.Commerce;

//состояние коммерции города, сохраняется в файле мира
public sealed class CommerceState
{
    public List<CommercialFacility> Facilities { get; set; } = new();
    public List<CommerceTransaction> History { get; set; } = new();
    public long LastProcessedHour { get; set; }
    public double TotalRevenue { get; set; }
    public double TotalExpenses { get; set; }
    public long Revision { get; set; }

    //отмечает изменение состояния для интерфейса
    public void Touch() => Revision++;
}
