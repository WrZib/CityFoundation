using System;
using System.Collections.Generic;
using System.Linq;
using Library.Healthcare;
using Library.Models;
using Library.Population;
using Library.Simulation;
using Library.Transport;
using Xunit;

namespace Library.Tests
{
    public class HealthcareTests
    {
        private World CreateWorld()
        {
            var world = new World(seed: 1);
            world.Clock.SetSpeed(1);
            return world;
        }

        private Resident AddResident(World world, string name, bool isAlive = true)
        {
            var resident = new Resident
            {
                Id = world.City.NewId(),
                Name = name,
                IsAlive = isAlive,
                BirthDate = world.Clock.Now.AddYears(-30),
                HouseholdId = world.City.NewId()
            };
            world.City.Residents.Add(resident);
            return resident;
        }

        private MedicalFacility AddFacility(World world, int beds = 10, int slots = 5, bool withStaff = true)
        {
            var facility = new MedicalFacility
            {
                BuildingId = world.City.NewId(),
                Beds = beds,
                Occupied = 0,
                SlotsPerMinute = slots,
                Type = FacilityType.Hospital
            };
            world.City.Healthcare.Facilities.Add(facility);

            // Создаем здание для привязки
            var building = new CityBuilding { Id = facility.BuildingId, Kind = BuildingKind.MedicalHospital };
            world.City.Buildings.Add(building);

            // Создаем сотрудника, чтобы палата могла работать
            if (withStaff)
            {
                var doctor = AddResident(world, "Доктор");
                doctor.Employment = new EmploymentRecord { WorkplaceId = facility.BuildingId };
            }

            return facility;
        }

        // =====================================================================
        // ТЕСТЫ ДЛЯ PATIENT SERVICE
        // =====================================================================

        [Fact]
        public void RequestAdmission_Throws_IfSlotsPerMinuteIsZero()
        {
            var world = CreateWorld();
            var facility = AddFacility(world, slots: 0);
            var resident = AddResident(world, "Иван");

            var ex = Assert.Throws<InvalidOperationException>(() =>
                PatientService.RequestAdmission(world, facility.BuildingId, resident.Id));
            Assert.Contains("не может принимать", ex.Message);
        }

        [Fact]
        public void RequestAdmission_Throws_IfResidentIsDead()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Мертвый", isAlive: false);

            var ex = Assert.Throws<InvalidOperationException>(() =>
                PatientService.RequestAdmission(world, facility.BuildingId, resident.Id));
            Assert.Contains("живого жителя", ex.Message);
        }

        [Fact]
        public void RequestAdmission_Throws_IfResidentNotFound()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);

            Assert.Throws<InvalidOperationException>(() =>
                PatientService.RequestAdmission(world, facility.BuildingId, Guid.NewGuid()));
        }

        [Fact]
        public void RequestAdmission_AddsToQueue_And_RecordsHistory()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Иван");

            PatientService.RequestAdmission(world, facility.BuildingId, resident.Id);

            Assert.Single(facility.Queue);
            Assert.Equal(resident.Id, facility.Queue[0]);
            Assert.NotEmpty(facility.History);
            Assert.Contains(facility.History, h => h.TextMessage.Contains("запись на приём"));
        }

        [Fact]
        public void RequestAdmission_DoesNotDuplicate_IfAlreadyInQueue()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Иван");

            PatientService.RequestAdmission(world, facility.BuildingId, resident.Id);
            PatientService.RequestAdmission(world, facility.BuildingId, resident.Id);

            Assert.Single(facility.Queue);
        }

        [Fact]
        public void RequestAdmission_DoesNotDuplicate_IfAlreadyInEmergencyQueue()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Иван");
            facility.EmergencyQueue.Add(resident.Id);

            PatientService.RequestAdmission(world, facility.BuildingId, resident.Id);

            Assert.Empty(facility.Queue);
            Assert.Single(facility.EmergencyQueue);
        }

        [Fact]
        public void AdmitEmergency_AddsToEmergencyQueue()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Иван");

            var method = typeof(PatientService).GetMethod("AdmitEmergency",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            method?.Invoke(null, new object[] { world, facility.BuildingId, resident.Id });

            Assert.Single(facility.EmergencyQueue);
            Assert.NotEmpty(facility.History);
        }

        [Fact]
        public void AdmitEmergency_DoesNotDuplicate()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Иван");

            var method = typeof(PatientService).GetMethod("AdmitEmergency",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

            method?.Invoke(null, new object[] { world, facility.BuildingId, resident.Id });
            method?.Invoke(null, new object[] { world, facility.BuildingId, resident.Id });

            Assert.Single(facility.EmergencyQueue);
        }

        [Fact]
        public void Advance_DoesNothing_IfNotMultipleOfFiveMinutes()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Иван");
            facility.Queue.Add(resident.Id);

            world.Clock = GameClock.Restore(TimeSpan.FromMinutes(1).Ticks, 0, 1, false);

            PatientService.Advance(world);
            Assert.Single(facility.Queue);
        }

        [Fact]
        public void Advance_DischargesPatients_AtNoon()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            facility.Occupied = 10;

            var noon = GameClock.Epoch.AddHours(12);
            world.Clock = GameClock.Restore((noon - GameClock.Epoch).Ticks, 0, 1, false);

            PatientService.Advance(world);

            Assert.Equal(8, facility.Occupied);
            Assert.Contains(facility.History, h => h.TextMessage.Contains("Плановая выписка: 2"));
        }

        [Fact]
        public void Advance_DischargesAtLeastOne_AtNoon()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            facility.Occupied = 2;

            var noon = GameClock.Epoch.AddHours(12);
            world.Clock = GameClock.Restore((noon - GameClock.Epoch).Ticks, 0, 1, false);

            PatientService.Advance(world);

            Assert.Equal(1, facility.Occupied);
        }

        [Fact]
        public void Advance_DoesNotDischargeTwiceOnSameDay()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            facility.Occupied = 10;

            var noon = GameClock.Epoch.AddHours(12);
            world.Clock = GameClock.Restore((noon - GameClock.Epoch).Ticks, 0, 1, false);

            PatientService.Advance(world);
            PatientService.Advance(world);

            Assert.Equal(8, facility.Occupied);
        }

        [Fact]
        public void Advance_ProcessesEmergencyQueue_First()
        {
            var world = CreateWorld();
            var facility = AddFacility(world, beds: 1, slots: 1);
            var normalPatient = AddResident(world, "Обычный");
            var emergencyPatient = AddResident(world, "Экстренный");

            facility.Queue.Add(normalPatient.Id);
            facility.EmergencyQueue.Add(emergencyPatient.Id);

            world.Clock = GameClock.Restore(TimeSpan.FromMinutes(5).Ticks, 0, 1, false);

            PatientService.Advance(world);

            Assert.Equal(1, facility.Occupied);
            Assert.Equal(1, facility.Stats.Admissions);
            Assert.Single(facility.Queue);
            Assert.Empty(facility.EmergencyQueue);
        }

        [Fact]
        public void Advance_DoesNotAdmitEmergency_IfNoBeds()
        {
            var world = CreateWorld();
            var facility = AddFacility(world, beds: 1, slots: 1);
            facility.Occupied = 1;
            var patient = AddResident(world, "Экстренный");
            facility.EmergencyQueue.Add(patient.Id);

            world.Clock = GameClock.Restore(TimeSpan.FromMinutes(5).Ticks, 0, 1, false);
            PatientService.Advance(world);

            Assert.Single(facility.EmergencyQueue);
        }

        [Fact]
        public void Advance_ProcessesNormalQueue_IfEmergencyIsEmpty()
        {
            var world = CreateWorld();
            var facility = AddFacility(world, slots: 1);
            var patient = AddResident(world, "Обычный");
            facility.Queue.Add(patient.Id);

            world.Clock = GameClock.Restore(TimeSpan.FromMinutes(5).Ticks, 0, 1, false);
            PatientService.Advance(world);

            Assert.Empty(facility.Queue);
            Assert.Equal(1, facility.Stats.Admissions);
        }

        [Fact]
        public void Advance_DoesNotProcess_IfNoStaff()
        {
            var world = CreateWorld();
            var facility = AddFacility(world, withStaff: false);
            var patient = AddResident(world, "Обычный");
            facility.Queue.Add(patient.Id);

            world.Clock = GameClock.Restore(TimeSpan.FromMinutes(5).Ticks, 0, 1, false);
            PatientService.Advance(world);

            Assert.Single(facility.Queue);
        }

        [Fact]
        public void Advance_RemovesDeadResident_FromQueue()
        {
            var world = CreateWorld();
            var facility = AddFacility(world, slots: 1);
            var patient = AddResident(world, "Мертвый");
            facility.Queue.Add(patient.Id);
            patient.IsAlive = false;

            world.Clock = GameClock.Restore(TimeSpan.FromMinutes(5).Ticks, 0, 1, false);
            PatientService.Advance(world);

            Assert.Empty(facility.Queue);
            Assert.Equal(0, facility.Stats.Admissions);
        }

        [Fact]
        public void Discharge_DoesNothing_IfOccupiedIsZero()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Иван");
            facility.Occupied = 0;

            PatientService.Discharge(world, facility.BuildingId, resident.Id);

            Assert.Equal(0, facility.Occupied);
            Assert.Empty(facility.History);
        }

        [Fact]
        public void Discharge_DecrementsOccupied_And_RecordsHistory()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            var resident = AddResident(world, "Иван");
            facility.Occupied = 5;

            PatientService.Discharge(world, facility.BuildingId, resident.Id);

            Assert.Equal(4, facility.Occupied);
            Assert.Contains(facility.History, h => h.TextMessage.Contains("выписан"));
        }

        [Fact]
        public void Discharge_WorksEvenIfResidentNotFound()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            facility.Occupied = 5;

            PatientService.Discharge(world, facility.BuildingId, Guid.NewGuid());

            Assert.Equal(4, facility.Occupied);
            Assert.Empty(facility.History);
        }

        // =====================================================================
        // ТЕСТЫ ДЛЯ MEDICAL FACILITY SERVICE
        // =====================================================================

        [Fact]
        public void Place_Throws_IfFacilityLimitReached()
        {
            var world = CreateWorld();
            // Создаем 64 учреждения (лимит)
            for (int i = 0; i < 64; i++)
            {
                world.City.Healthcare.Facilities.Add(new MedicalFacility { BuildingId = world.City.NewId() });
            }

            var cell = new RoadCell(1, 1);
            var entrance = new RoadCell(1, 2);
            world.RoadNetwork.Rebuild(new[] { new Road(entrance, RoadType.Dirt, RoadDirection.TwoWay) });

            Assert.Throws<InvalidOperationException>(() =>
                new MedicalFacilityService().Place(world, cell, FacilityType.Clinic));
        }

        [Fact]
        public void Get_Throws_IfFacilityNotFound()
        {
            var world = CreateWorld();
            Assert.Throws<InvalidOperationException>(() => MedicalFacilityService.Get(world, Guid.NewGuid()));
        }

        [Fact]
        public void Find_ReturnsNull_IfFacilityNotFound()
        {
            var world = CreateWorld();
            Assert.Null(MedicalFacilityService.Find(world, Guid.NewGuid()));
        }

        [Fact]
        public void Find_ReturnsFacility_IfExists()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            Assert.NotNull(MedicalFacilityService.Find(world, facility.BuildingId));
        }

        [Fact]
        public void Describe_ReturnsEmpty_IfNoFacilities()
        {
            var world = CreateWorld();
            var result = MedicalFacilityService.Describe(world);
            Assert.Empty(result);
        }

        [Fact]
        public void DemolitionImpact_ReturnsNull_IfNotFound()
        {
            var world = CreateWorld();
            Assert.Null(MedicalFacilityService.DemolitionImpact(world, Guid.NewGuid()));
        }

        [Fact]
        public void DemolitionImpact_ReturnsString_IfFound()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);
            facility.Queue.Add(Guid.NewGuid());

            var impact = MedicalFacilityService.DemolitionImpact(world, facility.BuildingId);
            Assert.NotNull(impact);
            Assert.Contains("пациенты (1)", impact);
        }

        [Fact]
        public void Record_LimitsHistoryTo100Items()
        {
            var world = CreateWorld();
            var facility = AddFacility(world);

            for (int i = 0; i < 105; i++)
            {
                var method = typeof(MedicalFacilityService).GetMethod("Record",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                method?.Invoke(null, new object[] { world, facility, $"Event {i}" });
            }

            Assert.Equal(100, facility.History.Count);
        }

        // =====================================================================
        // ТЕСТЫ ДЛЯ HEALTHCARE CATALOG
        // =====================================================================

        [Fact]
        public void Profile_ReturnsCorrectProfile_ForClinic()
        {
            var profile = HealthcareCatalog.Profile(FacilityType.Clinic);
            Assert.Equal("Поликлиника", profile.Name);
            Assert.Equal(0, profile.Beds);
            Assert.Equal(4, profile.SlotsPerMinute);
        }

        [Fact]
        public void Profile_ReturnsCorrectProfile_ForHospital()
        {
            var profile = HealthcareCatalog.Profile(FacilityType.Hospital);
            Assert.Equal("Городская больница", profile.Name);
            Assert.Equal(40, profile.Beds);
            Assert.Equal(3, profile.AmbulanceKinds.Count);
        }

        [Fact]
        public void Profile_ReturnsCorrectProfile_ForPrivateHospital()
        {
            var profile = HealthcareCatalog.Profile(FacilityType.PrivateHospital);
            Assert.Equal("Частная больница", profile.Name);
            Assert.Equal(15, profile.Beds);
            Assert.Equal(2, profile.AmbulanceKinds.Count);
        }

        [Fact]
        public void Profile_ReturnsCorrectProfile_ForSpecializedCenter()
        {
            var profile = HealthcareCatalog.Profile(FacilityType.SpecializedCenter);
            Assert.Equal("Специализированный центр", profile.Name);
            Assert.Equal(10, profile.Beds);
            Assert.Empty(profile.AmbulanceKinds);
        }

        [Fact]
        public void Department_MapsCorrectly()
        {
            Assert.Equal(MedicalDepartments.Therapy, HealthcareCatalog.Department(MedicalSpecialization.Therapist));
            Assert.Equal(MedicalDepartments.Surgery, HealthcareCatalog.Department(MedicalSpecialization.Surgeon));
            Assert.Equal(MedicalDepartments.Cardiology, HealthcareCatalog.Department(MedicalSpecialization.Cardiologist));
            Assert.Equal(MedicalDepartments.Emergency, HealthcareCatalog.Department(MedicalSpecialization.Paramedic));
        }

        [Fact]
        public void Department_Throws_ForInvalidSpecialization()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => HealthcareCatalog.Department((MedicalSpecialization)999));
        }

        [Fact]
        public void NeedsSpecialization_ReturnsTrue_IfMatches()
        {
            var profile = HealthcareCatalog.Profile(FacilityType.Hospital);
            Assert.True(HealthcareCatalog.NeedsSpecialization(profile, MedicalSpecialization.Therapist));
            Assert.True(HealthcareCatalog.NeedsSpecialization(profile, MedicalSpecialization.Surgeon));
        }

        [Fact]
        public void NeedsSpecialization_ReturnsFalse_IfNotMatches()
        {
            var profile = HealthcareCatalog.Profile(FacilityType.Clinic);
            // В поликлинике нет хирургии
            Assert.False(HealthcareCatalog.NeedsSpecialization(profile, MedicalSpecialization.Surgeon));
        }

        [Fact]
        public void AllowedKinds_ReturnsCorrectKinds_ForBasic()
        {
            var kinds = HealthcareCatalog.AllowedKinds(CallSeverity.Basic);
            Assert.Contains(AmbulanceKind.Basic, kinds);
            Assert.Contains(AmbulanceKind.Emergency, kinds);
            Assert.Contains(AmbulanceKind.Resuscitation, kinds);
        }

        [Fact]
        public void AllowedKinds_ReturnsCorrectKinds_ForResuscitation()
        {
            var kinds = HealthcareCatalog.AllowedKinds(CallSeverity.Resuscitation);
            Assert.Single(kinds);
            Assert.Contains(AmbulanceKind.Resuscitation, kinds);
        }

        [Fact]
        public void CanServe_ReturnsTrue_IfAllowed()
        {
            Assert.True(HealthcareCatalog.CanServe(AmbulanceKind.Resuscitation, CallSeverity.Basic));
            Assert.True(HealthcareCatalog.CanServe(AmbulanceKind.Emergency, CallSeverity.Emergency));
        }

        [Fact]
        public void CanServe_ReturnsFalse_IfNotAllowed()
        {
            Assert.False(HealthcareCatalog.CanServe(AmbulanceKind.Basic, CallSeverity.Resuscitation));
        }

        [Fact]
        public void SpecializationName_ReturnsCorrectName()
        {
            Assert.Equal("Терапевт", HealthcareCatalog.SpecializationName(MedicalSpecialization.Therapist));
            Assert.Equal("Фельдшер скорой", HealthcareCatalog.SpecializationName(MedicalSpecialization.Paramedic));
        }

        [Fact]
        public void SeverityName_ReturnsCorrectName()
        {
            Assert.Equal("Обычный", HealthcareCatalog.SeverityName(CallSeverity.Basic));
            Assert.Equal("Критический", HealthcareCatalog.SeverityName(CallSeverity.Resuscitation));
        }

        [Fact]
        public void CrewStatusName_ReturnsCorrectName()
        {
            Assert.Equal("На базе", HealthcareCatalog.CrewStatusName(CrewStatus.NotOnCall));
            Assert.Equal("Везет в больницу", HealthcareCatalog.CrewStatusName(CrewStatus.Transporting));
        }

        [Fact]
        public void DepartmentToName_ReturnsCorrectName()
        {
            Assert.Equal("Терапия", HealthcareCatalog.DepartmentToName(MedicalDepartments.Therapy));
            Assert.Equal("Реанимация", HealthcareCatalog.DepartmentToName(MedicalDepartments.IntensiveCare));
        }

        // =====================================================================
        // ТЕСТЫ ДЛЯ AMBULANCE SERVICE
        // =====================================================================

        [Fact]
        public void RequestCall_Throws_IfResidentIsDead()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Мертвый", isAlive: false);
            var cell = new RoadCell(1, 1);

            Assert.Throws<InvalidOperationException>(() =>
                AmbulanceService.RequestCall(world, resident.Id, cell, CallSeverity.Basic));
        }

        [Fact]
        public void RequestCall_CreatesCall_WithCorrectDeadline()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Иван");
            var cell = new RoadCell(1, 1);

            var call = AmbulanceService.RequestCall(world, resident.Id, cell, CallSeverity.Resuscitation);

            Assert.Equal(CallSeverity.Resuscitation, call.Severity);
            Assert.Equal(CallStatus.Pending, call.Status);
            Assert.Equal(world.Clock.Now.AddMinutes(15), call.Deadline);
        }

        [Fact]
        public void RequestCall_CreatesCall_WithDeadline30_ForEmergency()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Иван");
            var call = AmbulanceService.RequestCall(world, resident.Id, new RoadCell(1, 1), CallSeverity.Emergency);

            Assert.Equal(world.Clock.Now.AddMinutes(30), call.Deadline);
        }

        [Fact]
        public void RequestCall_CreatesCall_WithDeadline60_ForBasic()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Иван");
            var call = AmbulanceService.RequestCall(world, resident.Id, new RoadCell(1, 1), CallSeverity.Basic);

            Assert.Equal(world.Clock.Now.AddMinutes(60), call.Deadline);
        }

        [Fact]
        public void Advance_KillsPatient_IfDeadlineExpired()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Иван");
            var call = AmbulanceService.RequestCall(world, resident.Id, new RoadCell(1, 1), CallSeverity.Resuscitation);

            world.Clock = GameClock.Restore(TimeSpan.FromMinutes(20).Ticks, 0, 1, false);

            AmbulanceService.Advance(world);

            Assert.False(resident.IsAlive);
            Assert.Equal(CallStatus.Cancelled, call.Status);
            Assert.Equal(1, world.City.Deaths);
        }

        [Fact]
        public void Advance_DoesNotKillPatient_IfDeadlineNotExpired()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Иван");
            AmbulanceService.RequestCall(world, resident.Id, new RoadCell(1, 1), CallSeverity.Resuscitation);

            world.Clock = GameClock.Restore(TimeSpan.FromMinutes(10).Ticks, 0, 1, false);

            AmbulanceService.Advance(world);

            Assert.True(resident.IsAlive);
        }

        [Fact]
        public void Advance_DoesNotAssignCrew_IfNoneAvailable()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Иван");
            var call = AmbulanceService.RequestCall(world, resident.Id, new RoadCell(1, 1), CallSeverity.Basic);

            AmbulanceService.Advance(world);

            Assert.Equal(CallStatus.Pending, call.Status);
        }

        [Fact]
        public void Advance_DoesNotAssignCrew_IfKindNotMatch()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Иван");
            var facility = AddFacility(world);

            var crew = new AmbulanceCrew
            {
                Id = world.City.NewId(),
                FacilityId = facility.BuildingId,
                VehicleId = world.City.NewId(),
                Kind = AmbulanceKind.Basic,
                Status = CrewStatus.NotOnCall
            };
            world.City.Healthcare.Crews.Add(crew);

            var call = AmbulanceService.RequestCall(world, resident.Id, new RoadCell(1, 1), CallSeverity.Resuscitation);

            AmbulanceService.Advance(world);

            Assert.Equal(CallStatus.Pending, call.Status);
        }

        [Fact]
        public void Advance_CrewArrives_ChangesStatusToOnHome()
        {
            var world = CreateWorld();
            var resident = AddResident(world, "Иван");
            var facility = AddFacility(world);
            var call = AmbulanceService.RequestCall(world, resident.Id, new RoadCell(1, 1), CallSeverity.Basic);

            var crew = new AmbulanceCrew
            {
                Id = world.City.NewId(),
                FacilityId = facility.BuildingId,
                VehicleId = world.City.NewId(),
                Kind = AmbulanceKind.Basic,
                Status = CrewStatus.OnTheWay,
                CurrentCallId = call.Id
            };
            world.City.Healthcare.Crews.Add(crew);

            var vehicle = new Vehicle { Id = crew.VehicleId, Journey = new Journey { Status = JourneyStatus.Arrived } };
            world.City.Vehicles.Add(vehicle);

            AmbulanceService.Advance(world);

            Assert.Equal(CallStatus.OnHome, call.Status);
            Assert.Equal(CrewStatus.OnCall, crew.Status);
        }
    }
}