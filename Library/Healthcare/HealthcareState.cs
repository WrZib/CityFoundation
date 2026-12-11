using Library.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Library.Healthcare
{
    public sealed class HealthcareState
    {
        public List<MedicalFacility> Facilities { get; set; } = new List<MedicalFacility>(); //Все учреждения
        public List<AmbulanceCrew> Crews { get; set; } = new List<AmbulanceCrew>(); //Все бригады скорой помощи
        public List<MedicalCall> Calls { get; set; } = new List<MedicalCall>(); //Все звонки
        public long LastProcessedMinute { get; set; }
        public DateTime LastDischargeDate { get; set; } = DateTime.MinValue;
        public int LastIncidentHour { get; set; } = -1; //-1 => проверок еще не было
        [JsonIgnore] public long Revision { get; private set; }
        internal void Touch() => Revision++;
    }

    /// <summary>
    /// Мед.учреждение
    /// </summary>
    public sealed class MedicalFacility
    {
        public Guid BuildingId { get; set; }
        public FacilityType Type { get; set; }
        public List<MedicalDepartments> Departments { get; set; } = new List<MedicalDepartments>();
        public List<Guid> StaffPositionIds { get; set; } = new List<Guid>(); //ID сотрудников
        public List<Guid> AmbulanceVehicleIds { get; set; } = new List<Guid>(); //ID машин скорой помощи (только для Hospital при Emergency)
        public List<Guid> Queue { get; set; } = new List<Guid>(); //Очередь на приём
        public List<Guid> EmergencyQueue { get; set; } = new List<Guid>(); //Приоритетный список пациентов со скорой 
        public int Beds { get; set; } //Количество мест
        public int Occupied { get; set; } //Занятые места
        public int SlotsPerMinute { get; set; } //Пропускная способность
        public FacilityStats Stats { get; set; } = new FacilityStats(); //Статистика
        public List<FacilityEvent> History { get; set; } = new List<FacilityEvent> { };
    }

    /// <summary>
    /// Бригада скорой помощи
    /// </summary>
    public sealed class AmbulanceCrew
    {
        public Guid Id { get; set; }
        public Guid FacilityId { get; set; } //К какому учреждению прикрепелена
        public Guid VehicleId { get; set; } //Какая машина закреплена
        public AmbulanceKind Kind { get; set; } //Тип машины
        public Guid? CurrentCallId { get; set; } //Вызов
        public RoadCell? Position { get; set; } //Местоположение
        public CrewStatus Status { get; set; } = CrewStatus.NotOnCall;
        public bool IsAvailable => Status == CrewStatus.NotOnCall; //Доступна ли бригада для вызова
    }

    /// <summary>
    /// Звонок в скорую
    /// </summary>
    public sealed class MedicalCall
    {
        public Guid Id { get; set;}
        public Guid PatientResidentId { get; set; } //Кому помогаем
        public CallStatus Status { get; set; } = CallStatus.Pending;
        public RoadCell Position { get; set; } //Место вызова
        public CallSeverity Severity { get; set; } //Тип звонка
        public DateTime CreatedAt { get; set; }
        public DateTime? Deadline { get; set; } //Время, до которого должна приехать скорая
        public DateTime? FinishedAt { get; set; }
        public bool Terminal => Status is CallStatus.Delivered or CallStatus.Resolved or CallStatus.Cancelled; //Статус звонка
        public bool NeedsResuscitation => Severity == CallSeverity.Resuscitation;
    }

    /// <summary>
    /// Статистика
    /// </summary>
    public sealed class FacilityStats
    {
        public long Admissions { get; set; } //Количество очных приёмов
        public long CallsServed { get; set; } //Количество звонков в скорую
        public long Deaths { get; set; } //Количество смертей
    }

    /// <summary>
    /// Запись события
    /// </summary>
    public sealed record FacilityEvent(DateTime Date, string TextMessage);

    //----------- Перечисления (Enum) -------------
    /// <summary>
    /// Тип организации
    /// </summary>
    public enum FacilityType { Clinic, Hospital, PrivateHospital, SpecializedCenter } //Клиника, больница, частная больница, специализированный центр

    /// <summary>
    /// Специальности сотрудников
    /// </summary>
    public enum MedicalSpecialization { Therapist, Pediatrician, Surgeon, Cardiologist, Neurologist, Traumatologist, Anesthesiologist, Paramedic } //Терапевт, педиатр, хирург, кардиолог, невролог, травматолог, анестезиолог, фельдшер скорой

    /// <summary>
    /// Отделения
    /// </summary>
    public enum MedicalDepartments { Therapy, Pediatrics, Surgery, Cardiology, Neurology, Traumatology, IntensiveCare, Diagnostics, Emergency } //Терапия, педиатрия, хирургия, кардиология, неврология, травматология, интенсивная терапия, диагностика, неотложная помощь

    /// <summary>
    /// Виды скорой помощи
    /// </summary>
    public enum AmbulanceKind { Basic, Emergency, Resuscitation } //Простая, экстренная, реанимация

    /// <summary>
    /// Статус бригады скорой помощи
    /// </summary>
    public enum CrewStatus { NotOnCall, OnTheWay, OnCall, CrewReturn, Transporting, WaitingForBed } //Не на вызове, в пути, на вызове, возвращение, доставка больного, ожидание койки (для Resuscitation при нехватке мест)

    /// <summary>
    /// Статус вызова
    /// </summary>
    public enum CallStatus { Pending, Assigned, OnTheWay, OnHome, Resolved, Transporting, Delivered, Cancelled } //Ожидание ответа, принят, в пути, скорая на месте, попмогли на дому, едет, доставлен, отклонён

    /// <summary>
    /// Типы вызовов
    /// </summary>
    public enum CallSeverity { Basic, Emergency, Resuscitation } //Рутинный, срочный, критичный (по видам скорой)
}
