using Library.Models;
using Library.Simulation;

namespace Library.Healthcare;

public sealed class HealthcareSystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        var state = world.City.Healthcare;
        long ticks = world.Clock.ElapsedTicks;

        if (ticks % TimeSpan.TicksPerMinute != 0) return;

        long minute = ticks / TimeSpan.TicksPerMinute;
        if (minute <= state.LastProcessedMinute) return;
        state.LastProcessedMinute = minute;

        AmbulanceService.Advance(world);

        PatientService.Advance(world);

        ProcessDailyIncidents(world, state);
    }

    private void ProcessDailyIncidents(World world, HealthcareState state)
    {
        //Проверяем  текущий час
        var currentHour = world.Clock.Now.Hour;
        if (state.LastIncidentHour == currentHour) return;
        state.LastIncidentHour = currentHour;

        var aliveResidents = world.City.Residents.Where(r => r.IsAlive && r.AgeAt(world.Clock.Now) > 6).ToList();
        var facilities = state.Facilities;
        if (aliveResidents.Count == 0 || facilities.Count == 0) return;

        //За час проверяем 3-х случайных жителей
        int checks = Math.Min(3, aliveResidents.Count);

        for (int i = 0; i < checks; i++)
        {
            if (aliveResidents.Count == 0) break;

            int index = (int)(world.City.NextRandom() % (uint)aliveResidents.Count);
            var patient = aliveResidents[index];

            //Шанс, что человеку стало плохо за этот час
            if (world.City.RandomDouble() > 0.05) continue;

            //Шанс, что это экстренный случай
            bool isEmergency = world.City.RandomDouble() < 0.2;

            try
            {
                if (isEmergency)
                {
                    var availableCrew = state.Crews.FirstOrDefault(c => c.IsAvailable);
                    if (availableCrew != null)
                    {
                        var patientCell = new RoadCell((int)patient.Position.X, (int)patient.Position.Y);

                        if (world.RoadNetwork.Roads.ContainsKey(patientCell))
                        {
                            AmbulanceService.RequestCall(world, patient.Id, patientCell, CallSeverity.Emergency);
                            world.City.Log(world.Clock.Now, $"Скорая вызвана к жителю {patient.Name}. Ему стало плохо.");
                        }
                        else
                        {
                            var building = world.City.Buildings.FirstOrDefault(b => b.Id == patient.CurrentBuildingId);
                            var callCell = building?.Entrance ?? new RoadCell((int)patient.Position.X, (int)patient.Position.Y);

                            if (world.RoadNetwork.Roads.ContainsKey(callCell))
                            {
                                AmbulanceService.RequestCall(world, patient.Id, callCell, CallSeverity.Emergency);
                                world.City.Log(world.Clock.Now, $"Скорая вызвана к зданию, где находится {patient.Name}.");
                            }
                        }
                    }
                }
                else
                {
                    var clinic = facilities.FirstOrDefault(f => f.Queue.Count < 10 && f.SlotsPerMinute > 0);
                    if (clinic != null)
                        if (!clinic.Queue.Contains(patient.Id) && !clinic.EmergencyQueue.Contains(patient.Id))
                        {
                            PatientService.RequestAdmission(world, clinic.BuildingId, patient.Id);
                            world.City.Log(world.Clock.Now, $"{patient.Name} обратился за помощью.");
                        }
                }
            }
            catch (Exception ex)
            {
                world.City.Log(world.Clock.Now, $"Ошибка при обработке вызова для {patient.Name}: {ex.Message}");
            }
        }
    }
}