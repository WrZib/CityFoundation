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

    /// <summary>
    /// Раз в игровую минуту: обслужить очереди.
    /// </summary>
    public static void Advance(World world)
    {
        foreach (var facility in world.City.Healthcare.Facilities)
        {
            int slots = facility.SlotsPerMinute;
            if (slots <= 0) continue;

            bool changed = false;

            // 1. Экстренные (Приоритет): сначала проверяем наличие свободных коек
            while (slots > 0 && facility.EmergencyQueue.Count > 0)
            {
                if (facility.Occupied >= facility.Beds) break; // коек нет — ждём

                var patientId = facility.EmergencyQueue[0];
                facility.EmergencyQueue.RemoveAt(0);

                var patient = world.City.Residents.FirstOrDefault(r => r.Id == patientId && r.IsAlive);
                if (patient == null) continue; // если умер, просто выкидываем

                facility.Occupied++;
                facility.Stats.Admissions++;
                MedicalFacilityService.Record(world, facility, $"{patient.Name}: экстренная помощь, занята койка.");
                slots--;
                changed = true;
            }

            // 2. Обычные (без занятия коек)
            while (slots > 0 && facility.Queue.Count > 0)
            {
                var patientId = facility.Queue[0];
                facility.Queue.RemoveAt(0);

                var patient = world.City.Residents.FirstOrDefault(r => r.Id == patientId && r.IsAlive);
                if (patient == null) continue;

                facility.Stats.Admissions++;
                MedicalFacilityService.Record(world, facility, $"{patient.Name}: приём окончен.");
                slots--;
                changed = true;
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