namespace Library.ConstructionIndustry;

//состояние строительной промышленности города, сохраняется в файле мира
public sealed class ConstructionIndustryState
{
    public List<ConstructionFacility> Facilities { get; set; } = new();
    public Dictionary<BuildingMaterialType, double> Materials { get; set; } = new();
    public List<ConstructionProject> Projects { get; set; } = new();
    public List<ConstructionRecord> History { get; set; } = new();
    public long LastProcessedHour { get; set; }
    public long Revision { get; set; }
    public double TotalProduced { get; set; }
    public int ProjectsCompleted { get; set; }

    //отмечает изменение состояния для интерфейса
    public void Touch() => Revision++;
}
