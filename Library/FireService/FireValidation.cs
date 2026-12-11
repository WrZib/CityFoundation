using Library.Models;
using Library.Population;
using Library.Transport;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.FireService
{
    internal static class FireValidation
    {
        public static void Validate(World world, IReadOnlyDictionary<Guid, CityBuilding> buildings)
        {
            var state = world.City.Fire;
            if (state is null || state.Stations is null || state.Crews is null || state.Incidents is null ||
                state.Stations.Count > FireStationService.StationLimit || state.LastProcessedMinute < 0)
                Fail();

            var vehicles = world.City.Vehicles.ToDictionary(v => v.Id);
            var stationIds = new HashSet<Guid>();
            foreach (var s in state!.Stations)
            {
                if (s is null || s.CrewIds is null || s.Stats is null || s.History is null ||
                    !Enum.IsDefined(s.Type) || !buildings.TryGetValue(s.BuildingId, out var b) ||
                    b.Kind != BuildingKind.Workplace || !stationIds.Add(s.BuildingId) ||
                    s.VehicleCapacity < 1 || s.StaffCapacity < 1 || s.History.Count > FireStationService.HistoryLimit)
                    Fail();
            }

            var crewIds = new HashSet<Guid>();
            foreach (var c in state.Crews)
            {
                if (c is null || c.Id == Guid.Empty || !crewIds.Add(c.Id) ||
                    !stationIds.Contains(c.StationBuildingId) ||
                    !vehicles.TryGetValue(c.VehicleId, out var v) || v.Kind != VehicleKind.FireTruck ||
                    !Enum.IsDefined(c.VehicleType) || !Enum.IsDefined(c.Status))
                    Fail();
            }

            var incidentIds = new HashSet<Guid>();
            foreach (var i in state.Incidents)
            {
                if (i is null || i.Id == Guid.Empty || !incidentIds.Add(i.Id) ||
                    i.AssignedCrewIds is null || !Enum.IsDefined(i.Type) || !Enum.IsDefined(i.Severity) ||
                    !Enum.IsDefined(i.Status) || !double.IsFinite(i.Progress) || !double.IsFinite(i.RequiredWork) ||
                    i.Progress < 0 || i.RequiredWork <= 0 || i.AssignedCrewIds.Any(id => !crewIds.Contains(id)))
                    Fail();
            }
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void Fail() => throw new InvalidDataException("Повреждены данные пожарной службы (МЧС).");
    }
}
