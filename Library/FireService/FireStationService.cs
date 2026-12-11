using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Transport;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.FireService
{
    public sealed class FireStationService
    {
        internal const int StationLimit = 64;
        internal const int ActiveIncidentLimit = 100;
        internal const int TerminalHistoryLimit = 60;
        internal const int HistoryLimit = 100;

        private readonly JourneyService journeys = new();

        public FireStation Place(World world, RoadCell cell, FireStationType type)
        {
            if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
            var state = world.City.Fire;
            var profile = FireCatalog.Profile(type);

            PersonnelService.EnsureRoom(state.Stations.Count, 1, StationLimit);
            var staff = profile.Specializations.Select(kv => new PersonnelService.ServiceStaffSpec(
                DivisionName: kv.Key == FireSpecialization.FireOfficer ? "Командный состав" : "Боевой расчёт",
                JobName: FireCatalog.SpecializationName(kv.Key),
                Role: JobRole.Firefighter,
                Education: FireCatalog.RequiredEducation(kv.Key),
                Count: kv.Value)).ToList();

            PersonnelService.CheckServiceRoom(world.City.Personnel, 1,
                staff.Select(s => s.DivisionName).Distinct().Count(), staff.Count, staff.Sum(s => s.Count));

            var name = $"{profile.Name} {world.City.Buildings.Count + 1}";
            var building = new CityBuildingService().Place(world, cell, BuildingKind.Workplace, name);
            new PersonnelService().CreateServiceStaff(world, building, "Подразделение МЧС", staff);

            var station = new FireStation
            {
                BuildingId = building.Id,
                Type = type,
                VehicleCapacity = profile.VehicleCapacity,
                StaffCapacity = profile.StaffCapacity
            };
            state.Stations.Add(station);

            foreach (var (vehicleType, count) in profile.InitialVehicles)
                for (int i = 0; i < count; i++)
                    CreateCrew(world, station, building, vehicleType);

            Record(world, station, $"{profile.Name} заступила на дежурство ({station.CrewIds.Count} ед. техники).");
            state.Touch();
            return station;
        }

        public FireCrew AddVehicle(World world, Guid stationBuildingId, FireVehicleType vehicleType)
        {
            if (!Enum.IsDefined(vehicleType)) throw new ArgumentOutOfRangeException(nameof(vehicleType));
            var station = Get(world, stationBuildingId);
            if (station.CrewIds.Count >= station.VehicleCapacity)
                throw new InvalidOperationException($"Достигнута вместимость гаража ({station.VehicleCapacity} ед.).");

            var building = world.City.Buildings.First(b => b.Id == station.BuildingId);
            var crew = CreateCrew(world, station, building, vehicleType);
            Record(world, station, $"Добавлена техника: {FireCatalog.Vehicle(vehicleType).Name}.");
            world.City.Fire.Touch();
            return crew;
        }

        public FireIncident ReportIncident(World world, Guid targetBuildingId, FireIncidentType type, FireIncidentSeverity severity)
        {
            if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
            if (!Enum.IsDefined(severity)) throw new ArgumentOutOfRangeException(nameof(severity));

            var building = world.City.Buildings.FirstOrDefault(b => b.Id == targetBuildingId)
                ?? throw new InvalidOperationException("Целевое здание не найдено.");

            var state = world.City.Fire;
            if (state.Incidents.Any(i => !i.IsTerminal && i.TargetBuildingId == targetBuildingId))
                throw new InvalidOperationException($"На объекте «{building.Name}» уже идёт ликвидация ЧС.");
            if (state.Incidents.Count(i => !i.IsTerminal) >= ActiveIncidentLimit)
                throw new InvalidOperationException("Слишком много активных происшествий МЧС.");

            var incident = new FireIncident
            {
                Id = world.City.NewId(),
                Type = type,
                Severity = severity,
                TargetBuildingId = building.Id,
                TargetBuildingName = building.Name,
                Location = building.Entrance,
                Status = FireIncidentStatus.Reported,
                RequiredWork = FireCatalog.RequiredWork(severity),
                CreatedAt = world.Clock.Now
            };

            state.Incidents.Add(incident);
            world.City.Log(world.Clock.Now, $"МЧС: {FireCatalog.IncidentLabel(type)} — {building.Name}.");
            DispatchCrews(world, incident.Id);
            TrimIncidentHistory(state);
            state.Touch();
            return incident;
        }

        public int DispatchCrews(World world, Guid incidentId)
        {
            var state = world.City.Fire;
            var incident = state.Incidents.FirstOrDefault(i => i.Id == incidentId);
            if (incident is null || incident.IsTerminal) return 0;

            var target = world.City.Buildings.FirstOrDefault(b => b.Id == incident.TargetBuildingId);
            if (target is null) { CancelIncident(world, incident, "Объект снесён."); return 0; }

            int needed = FireCatalog.DesiredCrews(incident.Severity) - incident.AssignedCrewIds.Count;
            if (needed <= 0) return 0;

            var preferred = FireCatalog.PreferredVehicles(incident.Type);
            var stations = state.Stations.ToDictionary(s => s.BuildingId);
            var buildings = world.City.Buildings.ToDictionary(b => b.Id);
            var vehicles = world.City.Vehicles.ToDictionary(v => v.Id);

            var candidates = new List<(FireCrew Crew, FireStation Station, Vehicle Vehicle, int Rank, int Distance)>();
            foreach (var crew in state.Crews.Where(c => c.IsAvailable))
            {
                if (!stations.TryGetValue(crew.StationBuildingId, out var station)) continue;
                if (!buildings.TryGetValue(station.BuildingId, out var stationBuilding)) continue;
                if (!vehicles.TryGetValue(crew.VehicleId, out var vehicle)) continue;

                var route = world.RoadNetwork.FindShortestRoute(stationBuilding.Entrance, target.Entrance, TravelMode.Vehicle);
                if (route.Count == 0) continue;

                int rank = preferred.ToList().IndexOf(crew.VehicleType);
                if (rank < 0) rank = preferred.Count + 1;
                candidates.Add((crew, station, vehicle, rank, route.Count));
            }

            int dispatched = 0;
            foreach (var item in candidates.OrderBy(c => c.Rank).ThenBy(c => c.Distance).ThenBy(c => c.Crew.Id))
            {
                if (dispatched >= needed) break;
                var trip = journeys.Create(world, item.Station.BuildingId, target.Id, item.Vehicle.Position, TravelMode.Vehicle, item.Vehicle.MaximumSpeedKmH);
                if (trip.Status == JourneyStatus.Blocked) continue;

                item.Vehicle.Journey = trip;
                item.Crew.Status = FireCrewStatus.EnRoute;
                item.Crew.CurrentIncidentId = incident.Id;
                incident.AssignedCrewIds.Add(item.Crew.Id);
                Record(world, item.Station, $"Выезд ({FireCatalog.Vehicle(item.Crew.VehicleType).Name}) к «{target.Name}».");
                dispatched++;
            }

            if (dispatched > 0 && incident.Status == FireIncidentStatus.Reported)
                incident.Status = FireIncidentStatus.Dispatched;
            if (dispatched > 0) state.Touch();
            return dispatched;
        }

        public static FireStation Get(World world, Guid buildingId) =>
            Find(world, buildingId) ?? throw new InvalidOperationException("Подразделение МЧС не найдено.");

        public static FireStation? Find(World world, Guid buildingId) =>
            world.City.Fire.Stations.FirstOrDefault(s => s.BuildingId == buildingId);

        public static IReadOnlyList<FireStationSummary> Describe(World world, Guid? buildingId = null)
        {
            var stations = world.City.Fire.Stations.Where(s => !buildingId.HasValue || s.BuildingId == buildingId).ToArray();
            if (stations.Length == 0) return Array.Empty<FireStationSummary>();

            var ids = stations.Select(s => s.BuildingId).ToHashSet();
            var buildings = world.City.Buildings.Where(b => ids.Contains(b.Id)).ToDictionary(b => b.Id);
            var sites = world.City.Personnel.Sites.Where(s => ids.Contains(s.BuildingId)).ToDictionary(s => s.BuildingId);
            var seatsBySite = world.City.Personnel.Positions.ToLookup(p => p.SiteId);
            var employed = world.City.Residents.Where(r => r.IsAlive && r.Employment?.StaffPositionId != null)
                .ToLookup(r => r.Employment!.WorkplaceId);

            return stations.Select(s =>
            {
                var b = buildings[s.BuildingId];
                var crews = world.City.Fire.Crews.Where(c => c.StationBuildingId == s.BuildingId).ToArray();
                int seats = sites.TryGetValue(s.BuildingId, out var site) ? seatsBySite[site.Id].Count() : 0;
                return new FireStationSummary(b.Id, b.Name, s.Type, b.Cell, world.RoadNetwork.Roads.ContainsKey(b.Entrance),
                    crews.Length, s.VehicleCapacity, crews.Count(c => c.IsAvailable), employed[b.Id].Count(), seats, s.Stats.IncidentsResolved);
            }).ToArray();
        }

        public static string? DemolitionImpact(World world, Guid buildingId)
        {
            if (Find(world, buildingId) is null) return null;
            int crews = world.City.Fire.Crews.Count(c => c.StationBuildingId == buildingId);
            return $"При сносе будут расформированы пожарные расчёты ({crews}) и списана их техника.";
        }

        internal static void Remove(World world, Guid buildingId)
        {
            var state = world.City.Fire;
            foreach (var incident in state.Incidents.Where(i => !i.IsTerminal && i.TargetBuildingId == buildingId).ToArray())
                CancelIncident(world, incident, "Объект снесён.");

            var station = state.Stations.FirstOrDefault(s => s.BuildingId == buildingId);
            if (station is null) return;

            var crews = state.Crews.Where(c => c.StationBuildingId == buildingId).ToArray();
            var crewIds = crews.Select(c => c.Id).ToHashSet();
            var vehicleIds = crews.Select(c => c.VehicleId).ToHashSet();

            foreach (var incident in state.Incidents.Where(i => !i.IsTerminal))
            {
                incident.AssignedCrewIds.RemoveAll(crewIds.Contains);
                if (incident.AssignedCrewIds.Count == 0 && incident.Status != FireIncidentStatus.Reported)
                    incident.Status = FireIncidentStatus.Reported;
            }

            world.City.Vehicles.RemoveAll(v => vehicleIds.Contains(v.Id));
            state.Crews.RemoveAll(c => c.StationBuildingId == buildingId);
            state.Stations.Remove(station);
            state.Touch();
        }

        internal static void CancelIncident(World world, FireIncident incident, string reason)
        {
            if (incident.IsTerminal) return;
            incident.Status = FireIncidentStatus.Cancelled;
            incident.ResolvedAt = world.Clock.Now;

            var js = new JourneyService();
            foreach (var crewId in incident.AssignedCrewIds.ToArray())
            {
                var crew = world.City.Fire.Crews.FirstOrDefault(c => c.Id == crewId);
                if (crew != null) ReturnCrewToBase(world, crew, js);
            }
            incident.AssignedCrewIds.Clear();
            world.City.Log(world.Clock.Now, $"МЧС: вызов «{incident.TargetBuildingName}» отменён ({reason}).");
            world.City.Fire.Touch();
        }

        internal static void ReturnCrewToBase(World world, FireCrew crew, JourneyService js)
        {
            crew.CurrentIncidentId = null;
            var vehicle = world.City.Vehicles.FirstOrDefault(v => v.Id == crew.VehicleId);
            var stationBuilding = world.City.Buildings.FirstOrDefault(b => b.Id == crew.StationBuildingId);
            if (vehicle is null || stationBuilding is null) { crew.Status = FireCrewStatus.Idle; return; }

            var trip = js.Create(world, null, stationBuilding.Id, vehicle.Position, TravelMode.Vehicle, vehicle.MaximumSpeedKmH);
            if (trip.Status == JourneyStatus.Blocked || trip.IsFinished)
            {
                vehicle.Journey = null;
                vehicle.CurrentBuildingId = stationBuilding.Id;
                vehicle.Position = MapPosition.Center(stationBuilding.Entrance);
                crew.Status = FireCrewStatus.Idle;
            }
            else
            {
                vehicle.Journey = trip;
                crew.Status = FireCrewStatus.Returning;
            }
        }

        internal static void Record(World world, FireStation station, string message)
        {
            station.History.Add(new(world.Clock.Now, message));
            if (station.History.Count > HistoryLimit) station.History.RemoveAt(0);
        }

        internal static void TrimIncidentHistory(FireServiceState state)
        {
            var terminal = state.Incidents.Where(i => i.IsTerminal).OrderBy(i => i.ResolvedAt ?? i.CreatedAt).ToArray();
            int excess = terminal.Length - TerminalHistoryLimit;
            if (excess <= 0) return;
            var removeIds = terminal.Take(excess).Select(i => i.Id).ToHashSet();
            state.Incidents.RemoveAll(i => removeIds.Contains(i.Id));
        }

        private static FireCrew CreateCrew(World world, FireStation station, CityBuilding building, FireVehicleType vehicleType)
        {
            var spec = FireCatalog.Vehicle(vehicleType);
            var vehicle = new Vehicle
            {
                Id = world.City.NewId(),
                Kind = VehicleKind.FireTruck,
                CurrentBuildingId = building.Id,
                Position = MapPosition.Center(building.Entrance),
                Capacity = spec.CrewCapacity,
                MaximumSpeedKmH = spec.MaxSpeedKmH
            };
            world.City.Vehicles.Add(vehicle);

            var crew = new FireCrew
            {
                Id = world.City.NewId(),
                StationBuildingId = station.BuildingId,
                VehicleId = vehicle.Id,
                VehicleType = vehicleType
            };
            world.City.Fire.Crews.Add(crew);
            station.CrewIds.Add(crew.Id);
            return crew;
        }

        public static double StaffEfficiency(World world, Guid stationBuildingId)
        {
            var station = Find(world, stationBuildingId);
            if (station is null) return 0.35;
            var site = world.City.Personnel.Sites.FirstOrDefault(s => s.BuildingId == stationBuildingId);
            int seats = site != null
                ? world.City.Personnel.Positions.Count(p => p.SiteId == site.Id)
                : station.StaffCapacity;
            if (seats <= 0) return 1.0;

            int employed = world.City.Residents.Count(r =>
                r.IsAlive && r.Employment?.WorkplaceId == stationBuildingId && r.Employment.StaffPositionId != null);
            double ratio = Math.Clamp((double)employed / seats, 0.0, 1.0);
            return 0.35 + 0.65 * ratio;
        }
    }

    public sealed record FireStationSummary(
        Guid BuildingId, string Name, FireStationType Type, RoadCell Cell, bool HasRoad,
        int VehiclesCount, int VehicleCapacity, int AvailableCrews, int Employed, int Seats, long IncidentsResolved)
    {
        public string TypeLabel => FireCatalog.Profile(Type).Name;
        public string CellLabel => $"{Cell.X},{Cell.Y}";
        public string VehiclesLabel => $"{VehiclesCount}/{VehicleCapacity} (своб. {AvailableCrews})";
        public int EfficiencyPercent => Seats <= 0
            ? 100
            : (int)Math.Round((0.35 + 0.65 * Math.Clamp((double)Employed / Seats, 0.0, 1.0)) * 100.0);
        public string StaffingLabel => $"{Employed}/{Seats} ({EfficiencyPercent}%)";
    }
}
