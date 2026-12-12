using Library.Models;
using Library.Population;
using Library.Transport;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library.PoliceService
{
    internal static class PoliceValidation
    {
        public static void Validate(World world, IReadOnlyDictionary<Guid, CityBuilding> buildings)
        {
            var state = world.City.Police;
            if (state is null || state.Facilities is null || state.Units is null || state.Incidents is null || state.Inmates is null ||
                state.Facilities.Count > PoliceFacilityService.FacilityLimit || state.LastProcessedMinute < -1)
                Fail();

            var vehicles = world.City.Vehicles.ToDictionary(v => v.Id);
            var facilityIds = new HashSet<Guid>();
            foreach (var f in state!.Facilities)
            {
                if (f is null || f.UnitIds is null || f.Stats is null || f.History is null ||
                    !Enum.IsDefined(f.Type) || !buildings.TryGetValue(f.BuildingId, out var b) ||
                    b.Kind != BuildingKind.Workplace || !facilityIds.Add(f.BuildingId) ||
                    f.VehicleCapacity < 1 || f.StaffCapacity < 1 || f.InmateCapacity < 0 ||
                    f.History.Count > PoliceFacilityService.HistoryLimit)
                    Fail();
            }

            var unitIds = new HashSet<Guid>();
            foreach (var u in state.Units)
            {
                if (u is null || u.Id == Guid.Empty || !unitIds.Add(u.Id) ||
                    !facilityIds.Contains(u.FacilityBuildingId) ||
                    !vehicles.TryGetValue(u.VehicleId, out var v) || v.Kind != VehicleKind.PoliceCar ||
                    !Enum.IsDefined(u.VehicleType) || !Enum.IsDefined(u.Status))
                    Fail();
            }

            var incidentIds = new HashSet<Guid>();
            foreach (var i in state.Incidents)
            {
                if (i is null || i.Id == Guid.Empty || !incidentIds.Add(i.Id) ||
                    i.AssignedUnitIds is null || !Enum.IsDefined(i.Type) || !Enum.IsDefined(i.Severity) ||
                    !Enum.IsDefined(i.Status) || !double.IsFinite(i.CompletedWork) || !double.IsFinite(i.RequiredWork) ||
                    i.CompletedWork < 0 || i.RequiredWork <= 0 || i.SuspectsCount < 0 ||
                    i.AssignedUnitIds.Any(id => !unitIds.Contains(id)))
                    Fail();
            }

            var inmateIds = new HashSet<Guid>();
            foreach (var inmate in state.Inmates)
            {
                if (inmate is null || inmate.Id == Guid.Empty || !inmateIds.Add(inmate.Id) ||
                    !facilityIds.Contains(inmate.FacilityBuildingId) || inmate.Offense is null)
                    Fail();
            }
        }

        [DoesNotReturn]
        private static void Fail() => throw new InvalidDataException("Повреждены данные полиции и УИС.");
    }
}
