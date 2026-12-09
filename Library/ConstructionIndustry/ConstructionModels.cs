using Library.Models;

namespace Library.ConstructionIndustry;

//виды предприятий строительной промышленности
public enum ConstructionFacilityType { CementPlant, ConcretePlant, BrickFactory, ConstructionCompany }

//виды строительных материалов
public enum BuildingMaterialType { Cement, Concrete, Brick }

//виды строительных проектов
public enum ConstructionProjectType { ResidentialHouse, Infrastructure }

//состояния строительного проекта
public enum ConstructionProjectStatus { InProgress, Completed, Cancelled }

//предприятие строительной промышленности
public sealed class ConstructionFacility
{
    public Guid Id { get; set; }
    public Guid BuildingId { get; set; }
    public ConstructionFacilityType Type { get; set; }
    public bool Enabled { get; set; } = true;
    public double ProducedTotal { get; set; }
}

//описание строительного материала из справочника
public sealed record MaterialInfo(BuildingMaterialType Type, string Title, string Unit, double Price);

//рецепт выпуска материала на предприятии
public sealed record ProductionRecipe(ConstructionFacilityType FacilityType, BuildingMaterialType Output, double OutputPerHour,
    Dictionary<BuildingMaterialType, double> InputsPerHour);

//строительный проект организации
public sealed class ConstructionProject
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public ConstructionProjectType Type { get; set; }
    public ConstructionProjectStatus Status { get; set; } = ConstructionProjectStatus.InProgress;
    public double Progress { get; set; }
    public double RequiredWork { get; set; }
    public Dictionary<BuildingMaterialType, double> MaterialsSpent { get; set; } = new();
    public decimal Reward { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

//запись истории строительной промышленности
public sealed class ConstructionRecord
{
    public DateTime Date { get; set; }
    public string Kind { get; set; } = "";
    public string Message { get; set; } = "";
}

//сводка по предприятию для интерфейса
public sealed record ConstructionFacilitySummary(Guid BuildingId, string Name, ConstructionFacilityType Type, string TypeTitle,
    RoadCell Cell, bool Enabled, int Workers, double ProducedTotal);

//сводка по проекту для интерфейса
public sealed record ConstructionProjectSummary(Guid Id, string Name, string TypeTitle, string StatusTitle, double Progress,
    double RequiredWork, string MaterialsLabel, decimal Reward);
