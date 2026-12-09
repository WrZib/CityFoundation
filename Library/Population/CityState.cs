using Library.Education;
using Library.FireService;
using Library.Healthcare;
using Library.Industry;
using Library.Models;
using Library.Personnel;
using Library.PoliceService;
using Library.Textile;
using Library.Transport;
using System.Text.Json.Serialization;
using Library.Finance;
using Library.Commerce;
using Library.ConstructionIndustry;

namespace Library.Population;

public enum Sex { Female, Male }
public enum EducationLevel { None, Secondary, Vocational, Higher }
public enum BuildingKind { Home, Workplace, School, College, University, Airport, Seaport, BusStop, TransitControlCenter, FactoryWorkshop, AutoPlant, MedicalHospital, MedicalClinic, Shop, Cafe, GasStation, CementPlant, ConcretePlant, BrickFactory, ConstructionCompany }
public enum CommutePreference { Walk, Car, Bus }
public enum ResidentActivity { AtHome, Working, Studying, Walking, Driving, WaitingForBus, RidingBus, Blocked, Retired, Unemployed, Deceased, WaitingForActivity, Flying, Sailing }

public readonly record struct MapPosition(double X, double Y)
{
    public static MapPosition Center(RoadCell cell) => new(cell.X + .5, cell.Y + .5);
}

public sealed class CityBuilding
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public BuildingKind Kind { get; set; }
    public RoadCell Cell { get; set; }
    public RoadCell Entrance { get; set; }
    private int capacity;
    public int Capacity { get => Housing?.Capacity ?? capacity; set => capacity = value; }
    public HousingDetails? Housing { get; set; }
    public EducationLevel RequiredEducation { get; set; }
    public EducationLevel AwardedEducation { get; set; }
    public int StudyDaysRequired { get; set; } = 180;
}

public sealed class EducationRecord
{
    public EducationLevel Level { get; set; }
    public Guid? SchoolId { get; set; }
    public int StudyDays { get; set; }
    public DateTime? LastAttendanceDate { get; set; }
}

public sealed class EmploymentRecord
{
    public Guid WorkplaceId { get; set; }
    public DateTime HiredOn { get; set; }
    public int DaysWorked { get; set; }
    public DateTime? LastAttendanceDate { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? StaffPositionId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public EmploymentSource Source { get; set; }
}

public sealed class DailySchedule
{
    public double DepartureHour { get; set; } = 7.5;
    public double WorkEndHour { get; set; } = 17;
    public double SchoolEndHour { get; set; } = 14;
    public bool IsWeekday(DateTime now) => now.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
}

public sealed class Resident
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public Sex Sex { get; set; }
    public DateTime BirthDate { get; set; }
    public bool IsAlive { get; set; } = true;
    public Guid HouseholdId { get; set; }
    public List<Guid> ParentIds { get; set; } = new();
    public EducationRecord Education { get; set; } = new();
    public EmploymentRecord? Employment { get; set; }
    public DailySchedule Schedule { get; set; } = new();
    public CommutePreference Preference { get; set; }
    public bool PursueHigherEducation { get; set; }
    public Guid? OwnedVehicleId { get; set; }
    public Guid? CurrentVehicleId { get; set; }
    public Guid? CurrentBuildingId { get; set; }
    public Guid? CurrentScheduledTripId { get; set; }
    public Guid? CurrentBusBookingId { get; set; }
    public MapPosition Position { get; set; }
    public Journey? Journey { get; set; }
    public ResidentActivity Activity { get; set; } = ResidentActivity.AtHome;
    public string Problem { get; set; } = "";
    public int AgeAt(DateTime date)
    {
        int years = date.Year - BirthDate.Year;
        return years - (BirthDate.AddYears(years) > date ? 1 : 0);
    }
}

public sealed class Household
{
    public Guid Id { get; set; }
    public Guid? HomeId { get; set; }
    public int? ApartmentNumber { get; set; }
    public List<Guid> MemberIds { get; set; } = new();
    public Guid? MotherId { get; set; }
    public Guid? FatherId { get; set; }
    public DateTime? ExpectedBirthDate { get; set; }
    public int ChildrenBorn { get; set; }
}

public sealed class DemographySettings
{
    public double BirthChancePerFamilyPerDay { get; set; } = .0006;
    public int PregnancyDays { get; set; } = 280;
    public int MaximumChildren { get; set; } = 3;
    public double BaseDailyDeathChance { get; set; } = .000002;
    public int MaximumAgeYears { get; set; } = 100;
}

public sealed record CityEvent(DateTime Date, string Message);

/// <summary>Persistent city data contains IDs rather than object references or WPF objects.</summary>
public sealed class CityState
{
    public PersonnelState Personnel { get; set; } = new();
    public TextileState Textile { get; set; } = new();
    public HealthcareState Healthcare { get; set; } = new();
    public FireServiceState Fire { get; set; } = new();
    public PoliceServiceState Police { get; set; } = new();
    public EducationState Education { get; set; } = new();
    public IndustryState Industry { get; set; } = new();
    //состояние коммерции: магазины, кафе и автозаправки
    public CommerceState Commerce { get; set; } = new();
    //состояние строительной промышленности: заводы, материалы и проекты
    public ConstructionIndustryState ConstructionIndustry { get; set; } = new();
    public List<CityBuilding> Buildings { get; set; } = new();
    public List<Resident> Residents { get; set; } = new();
    public List<Household> Households { get; set; } = new();
    public List<Vehicle> Vehicles { get; set; } = new();
    public List<BusLine> BusLines { get; set; } = new();
    public List<BusPassengerBooking> BusBookings { get; set; } = new();
    public Library.Transport.ScheduledTransportState ScheduledTransport { get; set; } = new();
    public DemographySettings Demography { get; set; } = new();
    public DateTime LastDemographyDate { get; set; } = Simulation.GameClock.Epoch;
    public DateTime LastHousingWearDate { get; set; } = Simulation.GameClock.Epoch;
    public uint RandomState { get; set; } = 123456789;
    public int Births { get; set; }
    public int Deaths { get; set; }
    public long Revision { get; set; }
    public List<CityEvent> Events { get; set; } = new();
    public FinanceState Finance { get; set; } = new();

    public uint NextRandom()
    {
        uint value = RandomState == 0 ? 123456789 : RandomState;
        value ^= value << 13; value ^= value >> 17; value ^= value << 5;
        return RandomState = value;
    }
    public double RandomDouble() => NextRandom() / ((double)uint.MaxValue + 1);
    public Guid NewId()
    {
        Span<byte> bytes = stackalloc byte[16];
        for (int i = 0; i < 4; i++) System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes[(i * 4)..], NextRandom());
        return new Guid(bytes);
    }
    public void Log(DateTime date, string message)
    {
        Events.Add(new(date, message));
        if (Events.Count > 100) Events.RemoveRange(0, Events.Count - 100);
    }
}
