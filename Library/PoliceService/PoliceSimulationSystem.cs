using Library.Models;
using Library.Population;
using Library.Simulation;
using Library.Transport;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.PoliceService
{
    public sealed class PoliceSimulationSystem : ISimulationSystem
    {
        private const double AutoIncidentChancePerMinute = 0.0007;
        private readonly PoliceFacilityService service = new();
        private readonly JourneyService journeys = new();

        public void Update(World world, TimeSpan gameTimeStep)
        {
            long minute = world.Clock.ElapsedTicks / TimeSpan.TicksPerMinute;
            var state = world.City.Police;
            if (minute <= state.LastProcessedMinute) return;
            state.LastProcessedMinute = minute;

            bool changed = false;
            var vehicles = world.City.Vehicles.ToDictionary(v => v.Id);

            foreach (var unit in state.Units)
            {
                if (!vehicles.TryGetValue(unit.VehicleId, out var vehicle)) continue;
                if (unit.Status == PoliceUnitStatus.EnRoute && vehicle.Journey is { IsFinished: true })
                {
                    vehicle.Journey = null;
                    vehicle.CurrentBuildingId = null;
                    unit.Status = PoliceUnitStatus.OnScene;
                    changed = true;
                }
                else if (unit.Status == PoliceUnitStatus.Returning && vehicle.Journey is { IsFinished: true })
                {
                    vehicle.Journey = null;
                    vehicle.CurrentBuildingId = unit.FacilityBuildingId;
                    unit.Status = PoliceUnitStatus.Idle;
                    changed = true;
                }
            }

            var buildings = world.City.Buildings.ToDictionary(b => b.Id);
            var facilities = state.Facilities.ToDictionary(f => f.BuildingId);
            var unitsById = state.Units.ToDictionary(u => u.Id);

            foreach (var incident in state.Incidents.Where(i => !i.IsTerminal).ToArray())
            {
                if (!buildings.TryGetValue(incident.TargetBuildingId, out var target))
                {
                    PoliceFacilityService.CancelIncident(world, incident, "Объект отсутствует.");
                    changed = true;
                    continue;
                }

                if (incident.AssignedUnitIds.Count < PoliceCatalog.RequiredUnits(incident.Type, incident.Severity))
                    if (service.DispatchUnits(world, incident.Id) > 0) changed = true;

                var onScene = incident.AssignedUnitIds
                    .Select(id => unitsById.GetValueOrDefault(id))
                    .Where(u => u is { Status: PoliceUnitStatus.OnScene })
                    .Cast<PoliceUnit>()
                    .ToArray();

                if (onScene.Length > 0)
                {
                    incident.Status = PoliceIncidentStatus.InProgress;
                    double work = onScene.Sum(u =>
                        PoliceCatalog.Vehicle(u.VehicleType).WorkPerMinute *
                        PoliceFacilityService.StaffEfficiency(world, u.FacilityBuildingId)
                        );
                    incident.CompletedWork = Math.Min(incident.RequiredWork, incident.CompletedWork + work);
                    changed = true;
                }

                if (incident.CompletedWork >= incident.RequiredWork)
                {
                    incident.Status = PoliceIncidentStatus.Resolved;
                    incident.ResolvedAt = world.Clock.Now;

                    var involved = new HashSet<Guid>();
                    foreach (var unitId in incident.AssignedUnitIds.ToArray())
                    {
                        if (!unitsById.TryGetValue(unitId, out var unit)) continue;
                        involved.Add(unit.FacilityBuildingId);
                        PoliceFacilityService.ReturnUnitToBase(world, unit, journeys);
                    }

                    int admitted = PoliceFacilityService.AdmitSuspects(world, incident);
                    foreach (var facilityId in involved)
                    {
                        if (!facilities.TryGetValue(facilityId, out var facility)) continue;
                        facility.Stats.IncidentsResolved++;
                        PoliceFacilityService.Record(world, facility,
                            $"Пресечено: {PoliceCatalog.IncidentLabel(incident.Type)} ({incident.TargetBuildingName}), задержано: {admitted}.");
                    }

                    world.City.Log(world.Clock.Now,
                        $"Полиция: {PoliceCatalog.IncidentLabel(incident.Type)} — {incident.TargetBuildingName} (пресечено, задержано: {admitted}).");
                    PoliceFacilityService.TrimIncidentHistory(state);
                    changed = true;
                }
            }

            // Освобождение заключённых по истечении срока
            foreach (var inmate in state.Inmates.Where(i => !i.IsReleased && world.Clock.Now >= i.ReleaseAt).ToArray())
            {
                inmate.IsReleased = true;
                if (facilities.TryGetValue(inmate.FacilityBuildingId, out var facility))
                {
                    facility.Stats.InmatesReleased++;
                    PoliceFacilityService.Record(world, facility, $"Освобождён по окончании срока ({inmate.Offense}).");
                }
                changed = true;
            }
            if (changed) PoliceFacilityService.TrimInmateHistory(state);

            if (state.AutoGenerateIncidents && state.Facilities.Count > 0 && state.Incidents.Count(i => !i.IsTerminal) < 3 &&
                world.City.RandomDouble() < AutoIncidentChancePerMinute)
            {
                TrySpawnRandomIncident(world);
                changed = true;
            }

            if (changed) state.Touch();
        }

        private void TrySpawnRandomIncident(World world)
        {
            var policeIds = world.City.Police.Facilities.Select(f => f.BuildingId).ToHashSet();
            var fireIds = world.City.Fire.Stations.Select(s => s.BuildingId).ToHashSet();
            var busyIds = world.City.Police.Incidents.Where(i => !i.IsTerminal).Select(i => i.TargetBuildingId).ToHashSet();
            var targets = world.City.Buildings
                .Where(b => !policeIds.Contains(b.Id) && !fireIds.Contains(b.Id) && !busyIds.Contains(b.Id) &&
                            b.Kind is BuildingKind.Home or BuildingKind.Workplace or BuildingKind.School)
                .ToArray();
            if (targets.Length == 0) return;

            var target = targets[(int)(world.City.NextRandom() % (uint)targets.Length)];
            double typeRoll = world.City.RandomDouble();
            var type = typeRoll < 0.45 ? PoliceIncidentType.Disturbance
                : typeRoll < 0.80 ? PoliceIncidentType.Theft
                : typeRoll < 0.93 ? PoliceIncidentType.ArmedThreat
                : PoliceIncidentType.Riot;

            double sevRoll = world.City.RandomDouble();
            var severity = sevRoll < 0.5 ? PoliceIncidentSeverity.Low : sevRoll < 0.85 ? PoliceIncidentSeverity.Medium : PoliceIncidentSeverity.High;
            service.ReportIncident(world, target.Id, type, severity);
        }
    }
}
