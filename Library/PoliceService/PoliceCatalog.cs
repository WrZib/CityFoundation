using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.PoliceService
{
    public sealed record PoliceFacilitySpec(
    PoliceFacilityType Type,
    string Name,
    int VehicleCapacity,
    int StaffCapacity,
    int InmateCapacity,
    PoliceVehicleType[] InitialVehicles);

    public sealed record PoliceVehicleSpec(
        PoliceVehicleType Type,
        string Name,
        double SpeedKmh,
        double WorkPerMinute);

    public static class PoliceCatalog
    {
        public static readonly IReadOnlyList<PoliceFacilitySpec> FacilitySpecs =
        [
            new(PoliceFacilityType.PolicePost, "Опорный пункт полиции", 1, 4, 0,
            [PoliceVehicleType.PatrolCar]),
        new(PoliceFacilityType.PoliceDepartment, "Отдел полиции", 3, 12, 6,
            [PoliceVehicleType.PatrolCar, PoliceVehicleType.PatrolCar, PoliceVehicleType.SwatVan]),
        new(PoliceFacilityType.SwatBase, "База спецназа (ОМОН)", 4, 18, 0,
            [PoliceVehicleType.SwatVan, PoliceVehicleType.SwatVan, PoliceVehicleType.PatrolCar, PoliceVehicleType.PatrolCar]),
        new(PoliceFacilityType.CorrectionalFacility, "Исправительное учреждение (УИС)", 2, 15, 40,
            [PoliceVehicleType.PrisonTransport])
        ];

        public static readonly IReadOnlyList<PoliceVehicleSpec> VehicleSpecs =
        [
            new(PoliceVehicleType.PatrolCar, "Патрульный автомобиль (ППС)", 70, 14),
        new(PoliceVehicleType.SwatVan, "Спецтранспорт (ОМОН)", 65, 22),
        new(PoliceVehicleType.PrisonTransport, "Автозак (УИС)", 55, 10)
        ];

        public static PoliceFacilitySpec Facility(PoliceFacilityType type) =>
            FacilitySpecs.First(f => f.Type == type);

        public static PoliceVehicleSpec Vehicle(PoliceVehicleType type) =>
            VehicleSpecs.First(v => v.Type == type);

        public static double RequiredWork(PoliceIncidentSeverity severity) => severity switch
        {
            PoliceIncidentSeverity.Low => 250,
            PoliceIncidentSeverity.Medium => 450,
            PoliceIncidentSeverity.High => 750,
            _ => 400
        };

        public static int RequiredUnits(PoliceIncidentType type, PoliceIncidentSeverity severity)
        {
            int baseCount = severity switch
            {
                PoliceIncidentSeverity.High => 2,
                _ => 1
            };
            if (type is PoliceIncidentType.ArmedThreat or PoliceIncidentType.Riot && baseCount < 2)
                baseCount = 2;
            return baseCount;
        }

        public static int SuspectsFor(PoliceIncidentSeverity severity) => severity switch
        {
            PoliceIncidentSeverity.Low => 1,
            PoliceIncidentSeverity.Medium => 2,
            PoliceIncidentSeverity.High => 3,
            _ => 1
        };

        public static TimeSpan SentenceDuration(PoliceIncidentSeverity severity) => severity switch
        {
            PoliceIncidentSeverity.Low => TimeSpan.FromHours(12),
            PoliceIncidentSeverity.Medium => TimeSpan.FromHours(24),
            PoliceIncidentSeverity.High => TimeSpan.FromHours(48),
            _ => TimeSpan.FromHours(24)
        };

        public static string IncidentLabel(PoliceIncidentType type) => type switch
        {
            PoliceIncidentType.Disturbance => "Нарушение порядка",
            PoliceIncidentType.Theft => "Кража / грабёж",
            PoliceIncidentType.ArmedThreat => "Вооружённая угроза",
            PoliceIncidentType.Riot => "Массовые беспорядки",
            _ => type.ToString()
        };

        public static string SeverityLabel(PoliceIncidentSeverity severity) => severity switch
        {
            PoliceIncidentSeverity.Low => "Низкая",
            PoliceIncidentSeverity.Medium => "Средняя",
            PoliceIncidentSeverity.High => "Высокая",
            _ => severity.ToString()
        };
    }
}
