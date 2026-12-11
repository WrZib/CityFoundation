using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Transport;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.PoliceService
{
    public sealed class PoliceFacilityService
    {
        internal const int FacilityLimit = 64;
        internal const int ActiveIncidentLimit = 100;
        internal const int TerminalHistoryLimit = 60;
        internal const int ReleasedInmateHistoryLimit = 100;
        internal const int HistoryLimit = 100;

        private readonly JourneyService journeys = new();

        public PoliceFacility Place(World world, RoadCell cell, PoliceFacilityType type)
        {
            if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
            var state = world.City.Police;
            var spec = PoliceCatalog.Facility(type);

            PersonnelService.EnsureRoom(state.Facilities.Count, 1, FacilityLimit);
            var staff = BuildStaffPlan(spec);
            PersonnelService.CheckServiceRoom(world.City.Personnel, 1,
                staff.Select(s => s.DivisionName).Distinct().Count(), staff.Count, staff.Sum(s => s.Count));

            var name = $"{spec.Name} {world.City.Buildings.Count + 1}";
            var building = new CityBuildingService().Place(world, cell, BuildingKind.Workplace, name);
            new PersonnelService().CreateServiceStaff(world, building, "Подразделение полиции / УИС", staff);

            var facility = new PoliceFacility
            {
                BuildingId = building.Id,
                Type = type,
                VehicleCapacity = spec.VehicleCapacity,
                StaffCapacity = spec.StaffCapacity,
                InmateCapacity = spec.InmateCapacity
            };
            state.Facilities.Add(facility);

            foreach (var vehicleType in spec.InitialVehicles)
                CreateUnit(world, facility, building, vehicleType);

            Record(world, facility, $"{spec.Name} открыт ({facility.UnitIds.Count} ед. техники).");
            state.Touch();
            return facility;
        }

        public PoliceUnit AddVehicle(World world, Guid facilityBuildingId, PoliceVehicleType vehicleType)
        {
            if (!Enum.IsDefined(vehicleType)) throw new ArgumentOutOfRangeException(nameof(vehicleType));
            var facility = Get(world, facilityBuildingId);
            if (facility.UnitIds.Count >= facility.VehicleCapacity)
                throw new InvalidOperationException($"Достигнута вместимость автопарка ({facility.VehicleCapacity} ед.).");

            var building = world.City.Buildings.First(b => b.Id == facility.BuildingId);
            var unit = CreateUnit(world, facility, building, vehicleType);
            Record(world, facility, $"Добавлен транспорт: {PoliceCatalog.Vehicle(vehicleType).Name}.");
            world.City.Police.Touch();
            return unit;
        }

        public PoliceIncident ReportIncident(World world, Guid targetBuildingId, PoliceIncidentType type, PoliceIncidentSeverity severity)
        {
            if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
            if (!Enum.IsDefined(severity)) throw new ArgumentOutOfRangeException(nameof(severity));

            var building = world.City.Buildings.FirstOrDefault(b => b.Id == targetBuildingId)
                ?? throw new InvalidOperationException("Целевое здание не найдено.");

            var state = world.City.Police;
            if (state.Incidents.Any(i => !i.IsTerminal && i.TargetBuildingId == targetBuildingId))
                throw new InvalidOperationException($"На объекте «{building.Name}» уже работают наряды полиции.");
            if (state.Incidents.Count(i => !i.IsTerminal) >= ActiveIncidentLimit)
                throw new InvalidOperationException("Слишком много активных полицейских происшествий.");

            var incident = new PoliceIncident
            {
                Id = world.City.NewId(),
                TargetBuildingId = building.Id,
                TargetBuildingName = building.Name,
                Type = type,
                Severity = severity,
                Status = PoliceIncidentStatus.Reported,
                CreatedAt = world.Clock.Now,
                RequiredWork = PoliceCatalog.RequiredWork(severity),
                SuspectsCount = PoliceCatalog.SuspectsFor(severity)
            };

            state.Incidents.Add(incident);
            world.City.Log(world.Clock.Now, $"Полиция: {PoliceCatalog.IncidentLabel(type)} — {building.Name}.");
            DispatchUnits(world, incident.Id);
            TrimIncidentHistory(state);
            state.Touch();
            return incident;
        }

        public int DispatchUnits(World world, Guid incidentId)
        {
            var state = world.City.Police;
            var incident = state.Incidents.FirstOrDefault(i => i.Id == incidentId);
            if (incident is null || incident.IsTerminal) return 0;

            var target = world.City.Buildings.FirstOrDefault(b => b.Id == incident.TargetBuildingId);
            if (target is null) { CancelIncident(world, incident, "Объект снесён."); return 0; }

            int needed = PoliceCatalog.RequiredUnits(incident.Type, incident.Severity) - incident.AssignedUnitIds.Count;
            if (needed <= 0) return 0;

            var preferred = PreferredVehicles(incident.Type);
            var facilities = state.Facilities.ToDictionary(f => f.BuildingId);
            var buildings = world.City.Buildings.ToDictionary(b => b.Id);
            var vehicles = world.City.Vehicles.ToDictionary(v => v.Id);

            var candidates = new List<(PoliceUnit Unit, PoliceFacility Facility, Vehicle Vehicle, int Rank, int Distance)>();
            foreach (var unit in state.Units.Where(u => u.Status == PoliceUnitStatus.Idle))
            {
                if (!facilities.TryGetValue(unit.FacilityBuildingId, out var facility)) continue;
                if (!buildings.TryGetValue(facility.BuildingId, out var facilityBuilding)) continue;
                if (!vehicles.TryGetValue(unit.VehicleId, out var vehicle)) continue;

                var route = world.RoadNetwork.FindShortestRoute(facilityBuilding.Entrance, target.Entrance, TravelMode.Vehicle);
                if (route.Count == 0) continue;

                int rank = Array.IndexOf(preferred, unit.VehicleType);
                if (rank < 0) rank = preferred.Length + 1;
                candidates.Add((unit, facility, vehicle, rank, route.Count));
            }

            int dispatched = 0;
            foreach (var item in candidates.OrderBy(c => c.Rank).ThenBy(c => c.Distance).ThenBy(c => c.Unit.Id))
            {
                if (dispatched >= needed) break;
                var trip = journeys.Create(world, item.Facility.BuildingId, target.Id, item.Vehicle.Position, TravelMode.Vehicle, item.Vehicle.MaximumSpeedKmH);
                if (trip.Status == JourneyStatus.Blocked) continue;

                item.Vehicle.Journey = trip;
                item.Unit.Status = PoliceUnitStatus.EnRoute;
                item.Unit.CurrentIncidentId = incident.Id;
                incident.AssignedUnitIds.Add(item.Unit.Id);
                Record(world, item.Facility, $"Выезд ({PoliceCatalog.Vehicle(item.Unit.VehicleType).Name}) к «{target.Name}».");
                dispatched++;
            }

            if (dispatched > 0 && incident.Status == PoliceIncidentStatus.Reported)
                incident.Status = PoliceIncidentStatus.Dispatched;
            if (dispatched > 0) state.Touch();
            return dispatched;
        }

        public void ReleaseInmate(World world, Guid inmateId)
        {
            var state = world.City.Police;
            var inmate = state.Inmates.FirstOrDefault(i => i.Id == inmateId)
                ?? throw new InvalidOperationException("Заключённый не найден.");
            if (inmate.IsReleased) return;

            inmate.IsReleased = true;
            inmate.ReleaseAt = world.Clock.Now;
            var facility = Find(world, inmate.FacilityBuildingId);
            if (facility != null)
            {
                facility.Stats.InmatesReleased++;
                Record(world, facility, $"Освобождён досрочно ({inmate.Offense}).");
            }
            TrimInmateHistory(state);
            state.Touch();
        }

        public static PoliceFacility Get(World world, Guid buildingId) =>
            Find(world, buildingId) ?? throw new InvalidOperationException("Подразделение полиции / УИС не найдено.");

        public static PoliceFacility? Find(World world, Guid buildingId) =>
            world.City.Police.Facilities.FirstOrDefault(f => f.BuildingId == buildingId);

        public static IReadOnlyList<PoliceFacilitySummary> Describe(World world, Guid? buildingId = null)
        {
            var facilities = world.City.Police.Facilities.Where(f => !buildingId.HasValue || f.BuildingId == buildingId).ToArray();
            if (facilities.Length == 0) return Array.Empty<PoliceFacilitySummary>();

            var ids = facilities.Select(f => f.BuildingId).ToHashSet();
            var buildings = world.City.Buildings.Where(b => ids.Contains(b.Id)).ToDictionary(b => b.Id);
            var sites = world.City.Personnel.Sites.Where(s => ids.Contains(s.BuildingId)).ToDictionary(s => s.BuildingId);
            var seatsBySite = world.City.Personnel.Positions.ToLookup(p => p.SiteId);
            var employed = world.City.Residents.Where(r => r.IsAlive && r.Employment?.StaffPositionId != null)
                .ToLookup(r => r.Employment!.WorkplaceId);
            var inmatesByFacility = world.City.Police.Inmates.Where(i => !i.IsReleased)
                .ToLookup(i => i.FacilityBuildingId);

            return facilities.Select(f =>
            {
                var b = buildings[f.BuildingId];
                var units = world.City.Police.Units.Where(u => u.FacilityBuildingId == f.BuildingId).ToArray();
                int seats = sites.TryGetValue(f.BuildingId, out var site) ? seatsBySite[site.Id].Count() : 0;
                return new PoliceFacilitySummary(
                    b.Id, b.Name, f.Type, b.Cell, world.RoadNetwork.Roads.ContainsKey(b.Entrance),
                    units.Length, f.VehicleCapacity, units.Count(u => u.Status == PoliceUnitStatus.Idle),
                    employed[b.Id].Count(), seats, inmatesByFacility[f.BuildingId].Count(), f.InmateCapacity,
                    f.Stats.IncidentsResolved);
            }).ToArray();
        }

        public static string? DemolitionImpact(World world, Guid buildingId)
        {
            if (Find(world, buildingId) is null) return null;
            int units = world.City.Police.Units.Count(u => u.FacilityBuildingId == buildingId);
            int inmates = world.City.Police.Inmates.Count(i => !i.IsReleased && i.FacilityBuildingId == buildingId);
            return inmates > 0
                ? $"При сносе будут расформированы наряды ({units}), списана техника и освобождены содержащиеся лица ({inmates})."
                : $"При сносе будут расформированы полицейские наряды ({units}) и списана их техника.";
        }

        internal static void Remove(World world, Guid buildingId)
        {
            var state = world.City.Police;
            foreach (var incident in state.Incidents.Where(i => !i.IsTerminal && i.TargetBuildingId == buildingId).ToArray())
                CancelIncident(world, incident, "Объект снесён.");

            var facility = state.Facilities.FirstOrDefault(f => f.BuildingId == buildingId);
            if (facility is null) return;

            var units = state.Units.Where(u => u.FacilityBuildingId == buildingId).ToArray();
            var unitIds = units.Select(u => u.Id).ToHashSet();
            var vehicleIds = units.Select(u => u.VehicleId).ToHashSet();

            foreach (var incident in state.Incidents.Where(i => !i.IsTerminal))
            {
                incident.AssignedUnitIds.RemoveAll(unitIds.Contains);
                if (incident.AssignedUnitIds.Count == 0 && incident.Status != PoliceIncidentStatus.Reported)
                    incident.Status = PoliceIncidentStatus.Reported;
            }

            world.City.Vehicles.RemoveAll(v => vehicleIds.Contains(v.Id));
            state.Units.RemoveAll(u => u.FacilityBuildingId == buildingId);
            state.Inmates.RemoveAll(i => i.FacilityBuildingId == buildingId);
            state.Facilities.Remove(facility);
            state.Touch();
        }

        internal static int AdmitSuspects(World world, PoliceIncident incident)
        {
            var state = world.City.Police;
            if (incident.SuspectsCount <= 0) return 0;

            var activeCounts = state.Inmates
                .Where(i => !i.IsReleased)
                .GroupBy(i => i.FacilityBuildingId)
                .ToDictionary(g => g.Key, g => g.Count());

            var detentionFacilities = state.Facilities
                .Where(f => f.InmateCapacity > 0)
                .OrderByDescending(f => f.Type == PoliceFacilityType.CorrectionalFacility)
                .ThenByDescending(f => f.InmateCapacity - activeCounts.GetValueOrDefault(f.BuildingId))
                .ToArray();

            int remaining = incident.SuspectsCount;
            int admitted = 0;
            var duration = PoliceCatalog.SentenceDuration(incident.Severity);

            foreach (var facility in detentionFacilities)
            {
                int occupied = activeCounts.GetValueOrDefault(facility.BuildingId);
                int free = facility.InmateCapacity - occupied;
                if (free <= 0) continue;

                int take = Math.Min(remaining, free);
                for (int i = 0; i < take; i++)
                {
                    state.Inmates.Add(new PoliceInmate
                    {
                        Id = world.City.NewId(),
                        FacilityBuildingId = facility.BuildingId,
                        Offense = PoliceCatalog.IncidentLabel(incident.Type),
                        AdmittedAt = world.Clock.Now,
                        ReleaseAt = world.Clock.Now + duration,
                        IsReleased = false
                    });
                }

                activeCounts[facility.BuildingId] = occupied + take;
                facility.Stats.SuspectsDetained += take;
                Record(world, facility, $"Доставлены задержанные ({take} чел.): {PoliceCatalog.IncidentLabel(incident.Type)}.");
                remaining -= take;
                admitted += take;
                if (remaining <= 0) break;
            }

            return admitted;
        }

        internal static void CancelIncident(World world, PoliceIncident incident, string reason)
        {
            if (incident.IsTerminal) return;
            incident.Status = PoliceIncidentStatus.Cancelled;
            incident.ResolvedAt = world.Clock.Now;

            var js = new JourneyService();
            foreach (var unitId in incident.AssignedUnitIds.ToArray())
            {
                var unit = world.City.Police.Units.FirstOrDefault(u => u.Id == unitId);
                if (unit != null) ReturnUnitToBase(world, unit, js);
            }
            incident.AssignedUnitIds.Clear();
            world.City.Log(world.Clock.Now, $"Полиция: вызов «{incident.TargetBuildingName}» отменён ({reason}).");
            world.City.Police.Touch();
        }

        internal static void ReturnUnitToBase(World world, PoliceUnit unit, JourneyService js)
        {
            unit.CurrentIncidentId = null;
            var vehicle = world.City.Vehicles.FirstOrDefault(v => v.Id == unit.VehicleId);
            var facilityBuilding = world.City.Buildings.FirstOrDefault(b => b.Id == unit.FacilityBuildingId);
            if (vehicle is null || facilityBuilding is null) { unit.Status = PoliceUnitStatus.Idle; return; }

            var trip = js.Create(world, null, facilityBuilding.Id, vehicle.Position, TravelMode.Vehicle, vehicle.MaximumSpeedKmH);
            if (trip.Status == JourneyStatus.Blocked || trip.IsFinished)
            {
                vehicle.Journey = null;
                vehicle.CurrentBuildingId = facilityBuilding.Id;
                vehicle.Position = MapPosition.Center(facilityBuilding.Entrance);
                unit.Status = PoliceUnitStatus.Idle;
            }
            else
            {
                vehicle.Journey = trip;
                unit.Status = PoliceUnitStatus.Returning;
            }
        }

        internal static void Record(World world, PoliceFacility facility, string message)
        {
            facility.History.Add(new PoliceHistoryEntry { Date = world.Clock.Now, Message = message });
            if (facility.History.Count > HistoryLimit) facility.History.RemoveAt(0);
        }

        internal static void TrimIncidentHistory(PoliceServiceState state)
        {
            var terminal = state.Incidents.Where(i => i.IsTerminal).OrderBy(i => i.ResolvedAt ?? i.CreatedAt).ToArray();
            int excess = terminal.Length - TerminalHistoryLimit;
            if (excess <= 0) return;
            var removeIds = terminal.Take(excess).Select(i => i.Id).ToHashSet();
            state.Incidents.RemoveAll(i => removeIds.Contains(i.Id));
        }

        internal static void TrimInmateHistory(PoliceServiceState state)
        {
            var released = state.Inmates.Where(i => i.IsReleased).OrderBy(i => i.ReleaseAt).ToArray();
            int excess = released.Length - ReleasedInmateHistoryLimit;
            if (excess <= 0) return;
            var removeIds = released.Take(excess).Select(i => i.Id).ToHashSet();
            state.Inmates.RemoveAll(i => removeIds.Contains(i.Id));
        }

        private static PoliceVehicleType[] PreferredVehicles(PoliceIncidentType type) => type switch
        {
            PoliceIncidentType.ArmedThreat or PoliceIncidentType.Riot =>
                [PoliceVehicleType.SwatVan, PoliceVehicleType.PatrolCar, PoliceVehicleType.PrisonTransport],
            _ =>
                [PoliceVehicleType.PatrolCar, PoliceVehicleType.SwatVan, PoliceVehicleType.PrisonTransport]
        };

        private static List<PersonnelService.ServiceStaffSpec> BuildStaffPlan(PoliceFacilitySpec spec)
        {
            int command = Math.Max(1, spec.StaffCapacity / 4);
            int field = Math.Max(1, spec.StaffCapacity - command);
            string division = spec.Type == PoliceFacilityType.CorrectionalFacility ? "Служба охраны УИС"
                : spec.Type == PoliceFacilityType.SwatBase ? "Отряд спецназначения"
                : "Патрульно-постовая служба";

            return
            [
                new PersonnelService.ServiceStaffSpec("Командный состав", "Офицер полиции", JobRole.PoliceOfficer, default, command),
            new PersonnelService.ServiceStaffSpec(division, "Сотрудник подразделения", JobRole.PoliceOfficer, default, field)
            ];
        }

        private static PoliceUnit CreateUnit(World world, PoliceFacility facility, CityBuilding building, PoliceVehicleType vehicleType)
        {
            var spec = PoliceCatalog.Vehicle(vehicleType);
            var vehicle = new Vehicle
            {
                Id = world.City.NewId(),
                Kind = VehicleKind.PoliceCar,
                CurrentBuildingId = building.Id,
                Position = MapPosition.Center(building.Entrance),
                Capacity = 4,
                MaximumSpeedKmH = spec.SpeedKmh
            };
            world.City.Vehicles.Add(vehicle);

            var unit = new PoliceUnit
            {
                Id = world.City.NewId(),
                FacilityBuildingId = facility.BuildingId,
                VehicleId = vehicle.Id,
                VehicleType = vehicleType
            };
            world.City.Police.Units.Add(unit);
            facility.UnitIds.Add(unit.Id);
            return unit;
        }

        public static double StaffEfficiency(World world, Guid facilityBuildingId)
        {
            var facility = Find(world, facilityBuildingId);
            if (facility is null) return 0.35;
            var site = world.City.Personnel.Sites.FirstOrDefault(s => s.BuildingId == facilityBuildingId);
            int seats = site != null
                ? world.City.Personnel.Positions.Count(p => p.SiteId == site.Id)
                : facility.StaffCapacity;
            if (seats <= 0) return 1.0;

            int employed = world.City.Residents.Count(r =>
                r.IsAlive && r.Employment?.WorkplaceId == facilityBuildingId && r.Employment.StaffPositionId != null);
            double ratio = Math.Clamp((double)employed / seats, 0.0, 1.0);
            return 0.35 + 0.65 * ratio;
        }
    }

    public sealed record PoliceFacilitySummary(
        Guid BuildingId, string Name, PoliceFacilityType Type, RoadCell Cell, bool HasRoad,
        int VehiclesCount, int VehicleCapacity, int AvailableUnits, int Employed, int Seats,
        int InmatesCount, int InmateCapacity, long IncidentsResolved)
    {
        public string TypeLabel => PoliceCatalog.Facility(Type).Name;
        public string CellLabel => $"{Cell.X},{Cell.Y}";
        public string VehiclesLabel => $"{VehiclesCount}/{VehicleCapacity} (своб. {AvailableUnits})";
        public int EfficiencyPercent => Seats <= 0
        ? 100
        : (int)Math.Round((0.35 + 0.65 * Math.Clamp((double)Employed / Seats, 0.0, 1.0)) * 100.0);
        public string StaffingLabel => $"{Employed}/{Seats} ({EfficiencyPercent}%)";
        public string InmatesLabel => InmateCapacity > 0 ? $"{InmatesCount}/{InmateCapacity}" : "—";
    }
}
