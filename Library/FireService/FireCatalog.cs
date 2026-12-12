using Library.Population;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.FireService
{
    public static class FireCatalog
    {
        public sealed record FireStationProfile(
            FireStationType Type,
            string Name,
            int VehicleCapacity,
            int StaffCapacity,
            IReadOnlyDictionary<FireSpecialization, int> Specializations,
            IReadOnlyDictionary<FireVehicleType, int> InitialVehicles);

        public sealed record FireVehicleSpec(
            FireVehicleType Type,
            string Name,
            double MaxSpeedKmH,
            int CrewCapacity,
            double WorkPerMinute);

        public static IReadOnlyList<FireStationProfile> StationProfiles { get; } = new FireStationProfile[]
        {
        new(FireStationType.FirePost, "Пожарный пост", VehicleCapacity: 1, StaffCapacity: 5,
            new Dictionary<FireSpecialization, int>
            {
                [FireSpecialization.Firefighter] = 4,
                [FireSpecialization.FireOfficer] = 1
            },
            new Dictionary<FireVehicleType, int> { [FireVehicleType.Tanker] = 1 }),

        new(FireStationType.FireStation, "Пожарная часть", VehicleCapacity: 3, StaffCapacity: 10,
            new Dictionary<FireSpecialization, int>
            {
                [FireSpecialization.Firefighter] = 6,
                [FireSpecialization.Rescuer] = 3,
                [FireSpecialization.FireOfficer] = 1
            },
            new Dictionary<FireVehicleType, int>
            {
                [FireVehicleType.Tanker] = 1,
                [FireVehicleType.LadderTruck] = 1,
                [FireVehicleType.RescueUnit] = 1
            }),

        new(FireStationType.EmercomCenter, "Региональный центр МЧС", VehicleCapacity: 5, StaffCapacity: 16,
            new Dictionary<FireSpecialization, int>
            {
                [FireSpecialization.Firefighter] = 7,
                [FireSpecialization.Rescuer] = 6,
                [FireSpecialization.FireOfficer] = 3
            },
            new Dictionary<FireVehicleType, int>
            {
                [FireVehicleType.Tanker] = 1,
                [FireVehicleType.LadderTruck] = 1,
                [FireVehicleType.RescueUnit] = 1,
                [FireVehicleType.CommandVehicle] = 1,
                [FireVehicleType.HazmatUnit] = 1
            })
        };

        public static IReadOnlyList<FireVehicleSpec> VehicleSpecs { get; } = new FireVehicleSpec[]
        {
        new(FireVehicleType.Tanker, "Автоцистерна (АЦ)", 85, 6, 15),
        new(FireVehicleType.LadderTruck, "Автолестница (АЛ)", 75, 3, 18),
        new(FireVehicleType.RescueUnit, "Аварийно-спасательный автомобиль", 95, 5, 16),
        new(FireVehicleType.CommandVehicle, "Штабной автомобиль МЧС", 105, 4, 10),
        new(FireVehicleType.HazmatUnit, "Машина химзащиты (АРХЗ)", 80, 4, 20)
        };

        public static FireStationProfile Profile(FireStationType type) => StationProfiles.First(p => p.Type == type);
        public static FireVehicleSpec Vehicle(FireVehicleType type) => VehicleSpecs.First(v => v.Type == type);

        public static string IncidentLabel(FireIncidentType type) => type switch
        {
            FireIncidentType.ResidentialFire => "Бытовой пожар",
            FireIncidentType.HighRiseFire => "Пожар в высотке",
            FireIncidentType.IndustrialAccident => "Техногенная авария",
            FireIncidentType.ChemicalHazard => "Химическая утечка",
            _ => "ЧС"
        };

        public static string SeverityLabel(FireIncidentSeverity severity) => severity switch
        {
            FireIncidentSeverity.Low => "Низкая",
            FireIncidentSeverity.Medium => "Средняя",
            FireIncidentSeverity.High => "Высокая",
            _ => "—"
        };

        public static string SpecializationName(FireSpecialization spec) => spec switch
        {
            FireSpecialization.Firefighter => "Пожарный",
            FireSpecialization.Rescuer => "Спасатель МЧС",
            FireSpecialization.FireOfficer => "Начальник караула",
            _ => "Сотрудник МЧС"
        };

        public static EducationLevel RequiredEducation(FireSpecialization spec) => spec switch
        {
            FireSpecialization.FireOfficer => EducationLevel.Higher,
            FireSpecialization.Rescuer => EducationLevel.Vocational,
            _ => EducationLevel.Secondary
        };

        public static IReadOnlyList<FireVehicleType> PreferredVehicles(FireIncidentType type) => type switch
        {
            FireIncidentType.HighRiseFire => new[] { FireVehicleType.LadderTruck, FireVehicleType.Tanker, FireVehicleType.RescueUnit },
            FireIncidentType.IndustrialAccident => new[] { FireVehicleType.RescueUnit, FireVehicleType.Tanker, FireVehicleType.CommandVehicle },
            FireIncidentType.ChemicalHazard => new[] { FireVehicleType.HazmatUnit, FireVehicleType.RescueUnit, FireVehicleType.CommandVehicle },
            _ => new[] { FireVehicleType.Tanker, FireVehicleType.RescueUnit, FireVehicleType.LadderTruck }
        };

        public static double RequiredWork(FireIncidentSeverity severity) => severity switch
        {
            FireIncidentSeverity.Low => 250,
            FireIncidentSeverity.Medium => 450,
            FireIncidentSeverity.High => 750,
            _ => 400
        };

        public static int DesiredCrews(FireIncidentSeverity severity) => severity == FireIncidentSeverity.High ? 2 : 1;
    }
}
