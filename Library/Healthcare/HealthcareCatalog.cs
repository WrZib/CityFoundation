using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.Healthcare
{
    /// <summary>
    /// Справочник
    /// </summary>
    public static class HealthcareCatalog
    {
        //------------------------------------- УЧРЕЖДЕНИЯ -----------------------------------

        /// <summary>
        /// Шаблон учреждения
        /// </summary>
        /// <param name="Type">Тип</param>
        /// <param name="Name">Название</param>
        /// <param name="Departments">Список отделений</param>
        /// <param name="Beds">Количество мест</param>
        /// <param name="SlotsPerMinute">Скорость обработки в минуту</param>
        /// <param name="Specializations">Специализации сотрудников</param>
        /// <param name="AmbulanceKinds">Какие бригады разрешены</param>
        public sealed record FacilityProfile(
            FacilityType Type,
            string Name,
            IReadOnlyList<MedicalDepartments> Departments,
            int Beds,
            int SlotsPerMinute,
            IReadOnlyDictionary<MedicalSpecialization, int> Specializations,
            IReadOnlyDictionary<AmbulanceKind, int> AmbulanceKinds);

        /// <summary>
        /// Карточки для создания учреждений
        /// </summary>
        public static IReadOnlyList<FacilityProfile> Profiles { get; } = new FacilityProfile[]
        {
            new(FacilityType.Clinic, "Поликлиника",
                new[] { MedicalDepartments.Therapy, MedicalDepartments.Pediatrics, MedicalDepartments.Diagnostics },
                Beds: 0, SlotsPerMinute: 4,
                new Dictionary<MedicalSpecialization, int>
                    {
                        [MedicalSpecialization.Pediatrician] = 3,
                        [MedicalSpecialization.Therapist] = 3,
                    },
                    new Dictionary<AmbulanceKind, int>()),

            new(FacilityType.Hospital, "Городская больница",
                new[] { MedicalDepartments.Therapy, MedicalDepartments.Surgery, MedicalDepartments.Cardiology,
                        MedicalDepartments.Neurology, MedicalDepartments.Traumatology, MedicalDepartments.IntensiveCare,
                        MedicalDepartments.Diagnostics, MedicalDepartments.Emergency },
                Beds: 40, SlotsPerMinute: 3,
                new Dictionary<MedicalSpecialization, int>
                    {
                        [MedicalSpecialization.Therapist] = 2,
                        [MedicalSpecialization.Surgeon] = 2,
                        [MedicalSpecialization.Cardiologist] = 1,
                        [MedicalSpecialization.Neurologist] = 1,
                        [MedicalSpecialization.Traumatologist] = 1,
                        [MedicalSpecialization.Anesthesiologist] = 1,
                        [MedicalSpecialization.Paramedic] = 2
                    },
                    new Dictionary<AmbulanceKind, int>
                    {
                        [AmbulanceKind.Basic] = 1,
                        [AmbulanceKind.Emergency] = 1,
                        [AmbulanceKind.Resuscitation] = 1
                    }),

            new(FacilityType.PrivateHospital, "Частная больница",
                new[] { MedicalDepartments.Therapy, MedicalDepartments.Surgery, MedicalDepartments.Diagnostics },
                Beds: 15, SlotsPerMinute: 4,
                new Dictionary<MedicalSpecialization, int>
                    {
                        [MedicalSpecialization.Therapist] = 3,
                        [MedicalSpecialization.Surgeon] = 3,
                        [MedicalSpecialization.Paramedic] = 1
                    },
                    new Dictionary<AmbulanceKind, int>()
                    {
                        [AmbulanceKind.Basic] = 1,
                        [AmbulanceKind.Emergency] = 1,
                    }),

            new(FacilityType.SpecializedCenter, "Специализированный центр",
                new[] { MedicalDepartments.Cardiology, MedicalDepartments.Diagnostics },
                Beds: 10, SlotsPerMinute: 3,
                new Dictionary<MedicalSpecialization, int>
                    {
                        [MedicalSpecialization.Cardiologist] = 3,
                    },
                new Dictionary<AmbulanceKind, int>())
        };

        /// <summary>
        /// Получение карточки/профиля с нужным типом учреждения
        /// </summary>
        /// <param name="type">Тип учреждения</param>
        /// <returns>Профиль/карточку с интересующим типом</returns>
        public static FacilityProfile Profile(FacilityType type) => Profiles.First(p => p.Type == type);



        //------------------------------------- СПЕЦИАЛИЗАЦИИ -----------------------------------

        /// <summary>
        /// Соответствие врач - отделение
        /// </summary>
        /// <param name="specialization">Специализация врача</param>
        /// <returns>Отделение, где он может работать</returns>
        /// <exception cref="ArgumentOutOfRangeException">Нет подходящего отделения</exception>
        public static MedicalDepartments Department(MedicalSpecialization specialization) => specialization switch
        {
            MedicalSpecialization.Therapist => MedicalDepartments.Therapy,
            MedicalSpecialization.Pediatrician => MedicalDepartments.Pediatrics,
            MedicalSpecialization.Surgeon => MedicalDepartments.Surgery,
            MedicalSpecialization.Cardiologist => MedicalDepartments.Cardiology,
            MedicalSpecialization.Neurologist => MedicalDepartments.Neurology,
            MedicalSpecialization.Traumatologist => MedicalDepartments.Traumatology,
            MedicalSpecialization.Anesthesiologist => MedicalDepartments.IntensiveCare,
            MedicalSpecialization.Paramedic => MedicalDepartments.Emergency,
            _ => throw new ArgumentOutOfRangeException(nameof(specialization))
        };

        /// <summary>
        /// Нужен ли такой врач в учреждении
        /// </summary>
        /// <param name="profile">Карточка учреждения</param>
        /// <param name="specialization">Специализация врача</param>
        /// <returns>Нужен ли</returns>
        public static bool NeedsSpecialization(FacilityProfile profile, MedicalSpecialization specialization) =>
            profile.Departments.Contains(Department(specialization));



        //------------------------------------- СКОРАЯ -----------------------------------

        /// <summary>
        /// Миниамльный тип бригады под тяжесть вызова
        /// </summary>
        /// <param name="severity">Тип вызова</param>
        /// <returns>Тип бригады, которая может поехать</returns>
        /// <exception cref="ArgumentOutOfRangeException">Нет бригады под такой тип</exception>
        public static IReadOnlyList<AmbulanceKind> AllowedKinds(CallSeverity severity) => severity switch
        {
            CallSeverity.Basic => new[] { AmbulanceKind.Basic, AmbulanceKind.Emergency, AmbulanceKind.Resuscitation },
            CallSeverity.Emergency => new[] { AmbulanceKind.Emergency, AmbulanceKind.Resuscitation },
            CallSeverity.Resuscitation => new[] { AmbulanceKind.Resuscitation },
            _ => throw new ArgumentOutOfRangeException(nameof(severity))
        };

        /// <summary>
        /// Проверка, подходит ли бригада для назначения на вызов
        /// </summary>
        /// <param name="kind">Тип бригады</param>
        /// <param name="severity">Тип звонка</param>
        /// <returns>Подходит ли</returns>
        public static bool CanServe(AmbulanceKind kind, CallSeverity severity) =>
            AllowedKinds(severity).Contains(kind);


        public static string SpecializationName(MedicalSpecialization spec) => spec switch
        {
            MedicalSpecialization.Therapist => "Терапевт",
            MedicalSpecialization.Pediatrician => "Педиатр",
            MedicalSpecialization.Surgeon => "Хирург",
            MedicalSpecialization.Cardiologist => "Кардиолог",
            MedicalSpecialization.Neurologist => "Невролог",
            MedicalSpecialization.Traumatologist => "Травматолог",
            MedicalSpecialization.Anesthesiologist => "Анестезиолог",
            MedicalSpecialization.Paramedic => "Фельдшер скорой",
            _ => spec.ToString()
        };

        public static string SeverityName(CallSeverity severity) => severity switch
        {
            CallSeverity.Basic => "Обычный",
            CallSeverity.Emergency => "Срочный",
            CallSeverity.Resuscitation => "Критический",
            _ => severity.ToString()
        };


        public static string CrewStatusName(CrewStatus status) => status switch
        {
            CrewStatus.NotOnCall => "На базе",
            CrewStatus.OnTheWay => "В пути",
            CrewStatus.OnCall => "На вызове",
            CrewStatus.Transporting => "Везет в больницу",
            CrewStatus.CrewReturn => "Возвращается",
            CrewStatus.WaitingForBed => "Ожидает койку",
            _ => status.ToString()
        };

        public static string DepartmentToName(MedicalDepartments dept) => dept switch
        {
            MedicalDepartments.Therapy => "Терапия",
            MedicalDepartments.Pediatrics => "Педиатрия",
            MedicalDepartments.Surgery => "Хирургия",
            MedicalDepartments.Cardiology => "Кардиология",
            MedicalDepartments.Neurology => "Неврология",
            MedicalDepartments.Traumatology => "Травматология",
            MedicalDepartments.IntensiveCare => "Реанимация",
            MedicalDepartments.Diagnostics => "Диагностика",
            MedicalDepartments.Emergency => "Неотложная помощь",
            _ => dept.ToString()
        };
    }
}
