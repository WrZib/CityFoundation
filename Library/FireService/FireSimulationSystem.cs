using Library.Models;
using Library.Population;
using Library.Simulation;
using Library.Transport;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.FireService
{
    public sealed class FireSimulationSystem : ISimulationSystem
    {
        private const double AutoIncidentChancePerMinute = 0.0007;
        private readonly FireStationService service = new();
        private readonly JourneyService journeys = new();

        public void Update(World world, TimeSpan gameTimeStep)
        {
            long minute = world.Clock.ElapsedTicks / TimeSpan.TicksPerMinute;
            var state = world.City.Fire;
            if (minute <= state.LastProcessedMinute) return;
            state.LastProcessedMinute = minute;

            bool changed = false;
            var vehicles = world.City.Vehicles.ToDictionary(v => v.Id);

            foreach (var crew in state.Crews)
            {
                if (!vehicles.TryGetValue(crew.VehicleId, out var vehicle)) continue;
                if (crew.Status == FireCrewStatus.EnRoute && vehicle.Journey is { IsFinished: true })
                {
                    vehicle.Journey = null;
                    vehicle.CurrentBuildingId = null;
                    crew.Status = FireCrewStatus.OnScene;
                    changed = true;
                }
                else if (crew.Status == FireCrewStatus.Returning && vehicle.Journey is { IsFinished: true })
                {
                    vehicle.Journey = null;
                    vehicle.CurrentBuildingId = crew.StationBuildingId;
                    crew.Status = FireCrewStatus.Idle;
                    changed = true;
                }
            }

            var buildings = world.City.Buildings.ToDictionary(b => b.Id);
            var stations = state.Stations.ToDictionary(s => s.BuildingId);
            var crewsById = state.Crews.ToDictionary(c => c.Id);

            foreach (var incident in state.Incidents.Where(i => !i.IsTerminal).ToArray())
            {
                if (!buildings.TryGetValue(incident.TargetBuildingId, out var target))
                {
                    FireStationService.CancelIncident(world, incident, "Объект отсутствует.");
                    changed = true;
                    continue;
                }

                if (incident.AssignedCrewIds.Count < FireCatalog.DesiredCrews(incident.Severity))
                    if (service.DispatchCrews(world, incident.Id) > 0) changed = true;

                var onScene = incident.AssignedCrewIds
                    .Select(id => crewsById.GetValueOrDefault(id))
                    .Where(c => c is { Status: FireCrewStatus.OnScene })
                    .Cast<FireCrew>()
                    .ToArray();

                if (onScene.Length > 0)
                {
                    incident.Status = FireIncidentStatus.InProgress;
                    double work = onScene.Sum(c =>
                        FireCatalog.Vehicle(c.VehicleType).WorkPerMinute *
                        FireStationService.StaffEfficiency(world, c.StationBuildingId));
                    incident.Progress = Math.Min(incident.RequiredWork, incident.Progress + work);
                    changed = true;
                }
                else if (target.Kind == BuildingKind.Home && target.Housing != null && target.Housing.Wear < 100)
                {
                    double damage = Math.Min(0.25, 100 - target.Housing.Wear);
                    if (damage > 0.001) { HousingService.ApplyDamage(world, target.Id, damage); changed = true; }
                }

                if (incident.Progress >= incident.RequiredWork)
                {
                    incident.Status = FireIncidentStatus.Resolved;
                    incident.ResolvedAt = world.Clock.Now;

                    var involved = new HashSet<Guid>();
                    foreach (var crewId in incident.AssignedCrewIds.ToArray())
                    {
                        if (!crewsById.TryGetValue(crewId, out var crew)) continue;
                        involved.Add(crew.StationBuildingId);
                        FireStationService.ReturnCrewToBase(world, crew, journeys);
                    }

                    foreach (var stationId in involved)
                    {
                        if (!stations.TryGetValue(stationId, out var station)) continue;
                        station.Stats.IncidentsResolved++;
                        if (incident.Type is FireIncidentType.ResidentialFire or FireIncidentType.HighRiseFire)
                            station.Stats.FiresExtinguished++;
                        else
                            station.Stats.RescuesCompleted++;
                        FireStationService.Record(world, station, $"Ликвидировано: {FireCatalog.IncidentLabel(incident.Type)} ({incident.TargetBuildingName}).");
                    }

                    world.City.Log(world.Clock.Now, $"МЧС: {FireCatalog.IncidentLabel(incident.Type)} — {incident.TargetBuildingName} (ликвидировано).");
                    FireStationService.TrimIncidentHistory(state);
                    changed = true;
                }
            }

            if (state.AutoGenerateIncidents && state.Stations.Count > 0 && state.Incidents.Count(i => !i.IsTerminal) < 3 &&
                world.City.RandomDouble() < AutoIncidentChancePerMinute)
            {
                TrySpawnRandomIncident(world);
                changed = true;
            }

            if (changed) state.Touch();
        }

        private void TrySpawnRandomIncident(World world)
        {
            var fireIds = world.City.Fire.Stations.Select(s => s.BuildingId).ToHashSet();
            var busyIds = world.City.Fire.Incidents.Where(i => !i.IsTerminal).Select(i => i.TargetBuildingId).ToHashSet();
            var targets = world.City.Buildings
                .Where(b => !fireIds.Contains(b.Id) && !busyIds.Contains(b.Id) &&
                            b.Kind is BuildingKind.Home or BuildingKind.Workplace or BuildingKind.School)
                .ToArray();
            if (targets.Length == 0) return;

            var target = targets[(int)(world.City.NextRandom() % (uint)targets.Length)];
            var type = target.Kind == BuildingKind.Home
                ? (target.Housing?.Type == HousingType.HighRise ? FireIncidentType.HighRiseFire : FireIncidentType.ResidentialFire)
                : (world.City.RandomDouble() < 0.35 ? FireIncidentType.ChemicalHazard : FireIncidentType.IndustrialAccident);

            double roll = world.City.RandomDouble();
            var severity = roll < 0.5 ? FireIncidentSeverity.Low : roll < 0.85 ? FireIncidentSeverity.Medium : FireIncidentSeverity.High;
            service.ReportIncident(world, target.Id, type, severity);
        }
    }
}
