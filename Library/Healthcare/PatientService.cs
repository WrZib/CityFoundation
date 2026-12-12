using Library.Models;

namespace Library.Healthcare;

public static class PatientService
{
    /// <summary>
    /// Обычный житель пришёл на приём. Ставим в очередь.
    /// </summary>
    public static void RequestAdmission(World world, Guid facilityBuildingId, Guid residentId)
    {
        var facility = MedicalFacilityService.Get(world, facilityBuildingId);

        if (facility.SlotsPerMinute <= 0)
            throw new InvalidOperationException("Учреждение не может принимать пациентов.");

        var resident = world.City.Residents.FirstOrDefault(r => r.Id == residentId && r.IsAlive)
            ?? throw new InvalidOperationException("Выберите живого жителя.");

        if (facility.Queue.Contains(residentId) || facility.EmergencyQueue.Contains(residentId))
            return;

        facility.Queue.Add(residentId);
        MedicalFacilityService.Record(world, facility, $"{resident.Name}: запись на приём.");
        world.City.Healthcare.Touch();
    }

    /// <summary>
    /// Скорая привезла пациента (вызывается из AmbulanceService).
    /// </summary>
    internal static void AdmitEmergency(World world, Guid facilityBuildingId, Guid residentId)
    {
        var facility = MedicalFacilityService.Get(world, facilityBuildingId);
        if (facility.EmergencyQueue.Contains(residentId)) return;

        facility.EmergencyQueue.Add(residentId);
        MedicalFacilityService.Record(world, facility, $"Доставлен экстренный пациент.");
        world.City.Healthcare.Touch();
    }

    public static void Advance(World world)
    {
        var state = world.City.Healthcare;
        long ticks = world.Clock.ElapsedTicks;
        long currentMinute = ticks / TimeSpan.TicksPerMinute;

        if (world.Clock.Now.Hour == 12 && state.LastDischargeDate.Date < world.Clock.Now.Date)
        {
            state.LastDischargeDate = world.Clock.Now.Date;

            foreach (var facility in state.Facilities)
            {
                if (facility.Occupied > 0)
                {
                    int toDischarge = Math.Max(1, facility.Occupied / 5);
                    facility.Occupied -= toDischarge;

                    MedicalFacilityService.Record(world, facility, $"Плановая выписка: {toDischarge} чел.");
                    world.City.Healthcare.Touch();
                }
            }
        }

        if (currentMinute % 5 != 0) return;

        foreach (var facility in world.City.Healthcare.Facilities)
        {
            if (facility.SlotsPerMinute <= 0) continue;

            int staffCount = world.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == facility.BuildingId);
            if (staffCount <= 0)
            {
                continue;
            }

            bool changed = false;

            //Экстренные (Приоритет): занимают койку
            if (facility.EmergencyQueue.Count > 0)
            {
                if (facility.Occupied < facility.Beds)
                {
                    var patientId = facility.EmergencyQueue[0];
                    facility.EmergencyQueue.RemoveAt(0);

                    var patient = world.City.Residents.FirstOrDefault(r => r.Id == patientId && r.IsAlive);
                    if (patient != null)
                    {
                        facility.Occupied++;
                        facility.Stats.Admissions++;
                        MedicalFacilityService.Record(world, facility, $"{patient.Name}: экстренная помощь, занята койка.");
                        changed = true;
                    }
                }
            }
            //Обычные (без занятия коек)
            else if (facility.Queue.Count > 0)
            {
                var patientId = facility.Queue[0];
                facility.Queue.RemoveAt(0);

                var patient = world.City.Residents.FirstOrDefault(r => r.Id == patientId && r.IsAlive);
                if (patient != null)
                {
                    facility.Stats.Admissions++;
                    MedicalFacilityService.Record(world, facility, $"{patient.Name}: приём окончен.");
                    changed = true;
                }
            }

            if (changed) world.City.Healthcare.Touch();
        }
    }

    /// <summary>
    /// Выписка: освобождает койку.
    /// </summary>
    public static void Discharge(World world, Guid facilityBuildingId, Guid residentId)
    {
        var facility = MedicalFacilityService.Get(world, facilityBuildingId);
        if (facility.Occupied == 0) return;

        facility.Occupied--;
        var resident = world.City.Residents.FirstOrDefault(r => r.Id == residentId);
        if (resident != null)
            MedicalFacilityService.Record(world, facility, $"{resident.Name}: выписан.");

        world.City.Healthcare.Touch();
    }
}