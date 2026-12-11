using Library.Integration;
using Library.Models;
using Library.Personnel;
using Library.Simulation;
using Library.Transport;

namespace Library.Population;

public sealed class PopulationSystem : ISimulationSystem
{
    private readonly JourneyService journeys = new();
    private long lastHour = -1, cityRevision = -1, roadRevision = -1, personnelRevision = -1;

    public void Update(World world, TimeSpan gameTimeStep)
    {
        long hour = world.Clock.ElapsedTicks / TimeSpan.TicksPerHour;
        if (lastHour != hour || cityRevision != world.City.Revision || roadRevision != world.RoadNetwork.Revision ||
            personnelRevision != world.City.Personnel.Revision)
        {
            AssignActivities(world);
            lastHour = hour; cityRevision = world.City.Revision; roadRevision = world.RoadNetwork.Revision;
            personnelRevision = world.City.Personnel.Revision;
        }
        foreach (var person in world.City.Residents.Where(p => p.IsAlive)) UpdateResident(world, person, gameTimeStep);
    }

    public static void AssignActivities(World world)
    {
        var city = world.City;
        var sites = world.ActivitySites.GetSites(world).ToArray();
        var occupiedJobs = new Dictionary<Guid, int>(); var occupiedSchools = new Dictionary<Guid, int>();
        var staffing = city.Personnel.Sites.Count == 0 ? null : new StaffingIndex(city.Personnel);
        var occupiedSeats = new HashSet<Guid>();
        foreach (var person in city.Residents.Where(p => p.IsAlive))
        {
            if (person.CurrentScheduledTripId != null || person.CurrentBusBookingId != null)
            {
                if (person.Education.SchoolId is { } schoolId && CityBuildingService.Find(world, schoolId) is { } activeSchool)
                    occupiedSchools[schoolId] = occupiedSchools.GetValueOrDefault(schoolId) + 1;
                if (person.Employment is { } activeJob && CityBuildingService.Find(world, activeJob.WorkplaceId) is { } activeWork)
                {
                    occupiedJobs[activeJob.WorkplaceId] = occupiedJobs.GetValueOrDefault(activeJob.WorkplaceId) + 1;
                    if (activeJob.StaffPositionId is { } positionId) occupiedSeats.Add(positionId);
                }
                continue;
            }
            int age = person.AgeAt(world.Clock.Now);
            var school = CityBuildingService.Find(world, person.Education.SchoolId);
            if (school is null || age < 6 || age >= 65 || person.Education.Level >= school.AwardedEducation ||
                occupiedSchools.GetValueOrDefault(school.Id) >= school.Capacity)
                person.Education.SchoolId = null;
            else occupiedSchools[school.Id] = occupiedSchools.GetValueOrDefault(school.Id) + 1;
            var job = CityBuildingService.Find(world, person.Employment?.WorkplaceId);
            if (person.Employment?.StaffPositionId is Guid seatId)
            {
                var seat = staffing?.Find(seatId);
                var problem = job == null || seat == null || seat.Site.BuildingId != job.Id
                    ? "Штатное место или предприятие недоступно."
                    : PersonnelService.Eligibility(person, world.Clock.Now, job.RequiredEducation, seat.Job.Requirements);
                if (problem == null && (occupiedJobs.GetValueOrDefault(job!.Id) >= job.Capacity || !occupiedSeats.Add(seatId)))
                    problem = "Занятость превышает вместимость предприятия или штатного места.";
                if (problem != null) PersonnelService.Release(world, person, problem, staffing);
                else occupiedJobs[job!.Id] = occupiedJobs.GetValueOrDefault(job.Id) + 1;
                continue;
            }
            if (job is null || age < 18 || age >= 65 || person.Education.SchoolId != null ||
                person.Education.Level < job.RequiredEducation || occupiedJobs.GetValueOrDefault(job.Id) >= job.Capacity ||
                staffing?.Buildings.Contains(job.Id) == true)
                person.Employment = null;
            else occupiedJobs[job.Id] = occupiedJobs.GetValueOrDefault(job.Id) + 1;
        }
        foreach (var person in city.Residents.Where(p => p.IsAlive && p.CurrentScheduledTripId == null && p.CurrentBusBookingId == null))
        {
            int age = person.AgeAt(world.Clock.Now);
            var homeId = city.Households.FirstOrDefault(h => h.Id == person.HouseholdId)?.HomeId;
            var home = CityBuildingService.Find(world, homeId);
            if (home is null) continue;
            bool needsSchool = age is >= 6 and < 18 && person.Education.Level == EducationLevel.None ||
                age is >= 18 and < 65 && person.PursueHigherEducation && person.Education.Level < EducationLevel.Higher;
            if (needsSchool && person.Education.SchoolId is null &&
                person.Employment is not { Source: EmploymentSource.Manual, StaffPositionId: not null })
            {
                var choice = sites.Where(s => s.Kind == ActivitySiteKind.Education)
                    .Select(s => CityBuildingService.Find(world, s.Id)!)
                    .Where(b => b.AwardedEducation > person.Education.Level && b.RequiredEducation <= person.Education.Level &&
                        occupiedSchools.GetValueOrDefault(b.Id) < b.Capacity)
                    .OrderBy(b => Math.Abs(b.Entrance.X - home.Entrance.X) + Math.Abs(b.Entrance.Y - home.Entrance.Y))
                    .FirstOrDefault(b => world.RoadNetwork.FindShortestRoute(home.Entrance, b.Entrance, TravelMode.Pedestrian).Count > 0);
                if (choice != null)
                {
                    if (person.Employment is { } previousJob)
                    {
                        occupiedJobs[previousJob.WorkplaceId] = Math.Max(0, occupiedJobs.GetValueOrDefault(previousJob.WorkplaceId) - 1);
                        if (previousJob.StaffPositionId is Guid seatId) occupiedSeats.Remove(seatId);
                        PersonnelService.Release(world, person, "Зачисление на обучение", staffing);
                    }
                    person.Education.SchoolId = choice.Id; person.Education.StudyDays = 0;
                    Education.EducationFacilityService.RegisterEnrollment(world, choice.Id, person.Name);
                    occupiedSchools[choice.Id] = occupiedSchools.GetValueOrDefault(choice.Id) + 1;
                    city.Log(world.Clock.Now, $"{person.Name}: зачисление в {choice.Name}.");
                }
            }
            if (age is >= 18 and < 65 && person.Education.SchoolId is null && person.Employment is null)
            {
                var choice = sites.Where(s => s.Kind == ActivitySiteKind.Work).Select(s => CityBuildingService.Find(world, s.Id)!)
                    .Where(b => b.RequiredEducation <= person.Education.Level && occupiedJobs.GetValueOrDefault(b.Id) < b.Capacity)
                    .Select(b => (Building: b, Managed: staffing?.Buildings.Contains(b.Id) == true))
                    .Select(candidate => (candidate.Building, candidate.Managed, Seat: candidate.Managed
                        ? staffing!.FindAutomaticSeat(candidate.Building.Id, person, occupiedSeats) : null))
                    .Where(candidate => !candidate.Managed || candidate.Seat != null)
                    .OrderBy(candidate => Math.Abs(candidate.Building.Entrance.X - home.Entrance.X) +
                        Math.Abs(candidate.Building.Entrance.Y - home.Entrance.Y))
                    .FirstOrDefault(candidate => world.RoadNetwork.FindShortestRoute(home.Entrance, candidate.Building.Entrance, TravelMode.Pedestrian).Count > 0);
                if (choice.Building is { } job)
                {
                    if (choice.Seat is { } seat)
                    {
                        PersonnelService.Assign(world, person, seat, EmploymentSource.Automatic, staffing!);
                        occupiedSeats.Add(seat.Position.Id);
                    }
                    else
                    {
                        person.Employment = new() { WorkplaceId = job.Id, HiredOn = world.Clock.Now.Date };
                        city.Log(world.Clock.Now, $"{person.Name}: трудоустройство в {job.Name}.");
                    }
                    occupiedJobs[job.Id] = occupiedJobs.GetValueOrDefault(job.Id) + 1;
                }
            }
        }
    }

    private void UpdateResident(World world, Resident person, TimeSpan elapsed)
    {
        if (person.CurrentScheduledTripId != null || person.CurrentBusBookingId != null) return;
        bool allowBus = true;
        var family = world.City.Households.FirstOrDefault(h => h.Id == person.HouseholdId);
        Guid? destination = family?.HomeId;
        double hour = world.Clock.Now.TimeOfDay.TotalHours;
        if (person.Schedule.IsWeekday(world.Clock.Now) && hour >= person.Schedule.DepartureHour)
        {
            if (person.Education.SchoolId != null && hour < person.Schedule.SchoolEndHour) destination = person.Education.SchoolId;
            else if (person.Employment != null && hour < person.Schedule.WorkEndHour) destination = person.Employment.WorkplaceId;
        }
        if (destination is null || CityBuildingService.Find(world, destination) is null)
        { person.Activity = ResidentActivity.Blocked; person.Problem = "Нет жилья или здания назначения."; return; }

        if (person.CurrentVehicleId is { } vehicleId)
        {
            var vehicle = world.City.Vehicles.FirstOrDefault(v => v.Id == vehicleId);
            if (vehicle?.Kind == VehicleKind.Bus)
            {
                if (person.Journey != null) person.Journey.DestinationBuildingId = destination.Value;
                person.Activity = ResidentActivity.RidingBus; person.Position = vehicle.Position;
                person.Problem = vehicle.Journey?.Problem ?? ""; return;
            }
            if (vehicle?.Journey is { IsFinished: false } carTrip)
            {
                if (carTrip.DestinationBuildingId != destination) JourneyService.Retarget(carTrip, destination.Value);
                person.Position = vehicle.Position;
                person.Activity = carTrip.Status == JourneyStatus.Blocked ? ResidentActivity.Blocked : ResidentActivity.Driving;
                person.Problem = carTrip.Problem; return;
            }
            person.CurrentVehicleId = null;
        }

        if (person.Journey is { IsFinished: false } trip)
        {
            if (trip.Mode == TravelMode.Bus)
            {
                trip.TravelSeconds += elapsed.TotalSeconds;
                if (trip.DestinationBuildingId == destination && trip.TravelSeconds < 1800 &&
                    TransitSystem.FindLine(world, trip.OriginBuildingId, destination.Value) != null)
                { person.Activity = ResidentActivity.WaitingForBus; person.Problem = "Ожидание автобуса."; return; }
                person.Journey = null;
                allowBus = false; // Service unavailable or the wait exceeded thirty game minutes.
            }
            else
            {
                if (trip.DestinationBuildingId != destination) JourneyService.Retarget(trip, destination.Value);
                person.Position = journeys.Advance(world, trip, person.Position, elapsed);
                if (trip.HasDeparted) person.CurrentBuildingId = null;
                if (trip.IsFinished) person.CurrentBuildingId = trip.DestinationBuildingId;
                else
                {
                    person.Activity = trip.Status == JourneyStatus.Blocked ? ResidentActivity.Blocked : ResidentActivity.Walking;
                    person.Problem = trip.Problem; return;
                }
            }
        }

        if (person.CurrentBuildingId == destination)
        {
            Attend(world, person, destination.Value);
            return;
        }
        var car = world.City.Vehicles.FirstOrDefault(v => v.Id == person.OwnedVehicleId && v.OwnerResidentId == person.Id);
        if (person.Preference == CommutePreference.Car && car != null && !world.City.Incidents.IsBroken(car.Id) &&
            car.CurrentBuildingId == person.CurrentBuildingId &&
            Math.Abs(car.Position.X - person.Position.X) + Math.Abs(car.Position.Y - person.Position.Y) < .0001)
        {
            var planned = journeys.Create(world, person.CurrentBuildingId, destination.Value, person.Position, TravelMode.Vehicle, car.MaximumSpeedKmH);
            if (planned.Status != JourneyStatus.Blocked)
            {
                car.Journey = planned; person.CurrentVehicleId = car.Id; person.Journey = null;
                person.Activity = ResidentActivity.Driving; person.Problem = ""; return;
            }
        }
        if (allowBus && person.Preference == CommutePreference.Bus && TransitSystem.FindLine(world, person.CurrentBuildingId, destination.Value) != null &&
            person.Journey is null or { IsFinished: true })
        {
            person.Journey = new() { OriginBuildingId = person.CurrentBuildingId, DestinationBuildingId = destination.Value,
                Mode = TravelMode.Bus, Status = JourneyStatus.WaitingForBus };
            person.Activity = ResidentActivity.WaitingForBus; person.Problem = "Ожидание автобуса."; return;
        }
        person.Journey = journeys.Create(world, person.CurrentBuildingId, destination.Value, person.Position, TravelMode.Pedestrian);
        person.Activity = person.Journey.Status == JourneyStatus.Blocked ? ResidentActivity.Blocked : ResidentActivity.Walking;
        person.Problem = person.Journey.Problem;
    }

    private static void Attend(World world, Resident person, Guid siteId)
    {
        person.Problem = "";
        int age = person.AgeAt(world.Clock.Now);
        person.Activity = age >= 65 ? ResidentActivity.Retired : person.Employment is null && age >= 18 && person.Education.SchoolId is null
            ? ResidentActivity.Unemployed : ResidentActivity.AtHome;
        if (world.Clock.Now.Hour < 8 || !person.Schedule.IsWeekday(world.Clock.Now))
        {
            if (siteId == person.Education.SchoolId || siteId == person.Employment?.WorkplaceId)
                person.Activity = ResidentActivity.WaitingForActivity;
            return;
        }
        if (person.Education.SchoolId == siteId && world.Clock.Now.TimeOfDay.TotalHours < person.Schedule.SchoolEndHour)
        {
            person.Activity = ResidentActivity.Studying;
            if (person.Education.LastAttendanceDate == world.Clock.Now.Date) return;
            person.Education.LastAttendanceDate = world.Clock.Now.Date; person.Education.StudyDays++;
            var school = CityBuildingService.Find(world, siteId)!;
            if (person.Education.StudyDays >= school.StudyDaysRequired)
            {
                Education.EducationFacilityService.RegisterGraduate(world, school.Id, person.Name);
                person.Education.Level = school.AwardedEducation; person.Education.SchoolId = null;
                if (person.Education.Level is EducationLevel.Secondary or EducationLevel.Vocational &&
                    person.AgeAt(world.Clock.Now) < 25 && world.City.RandomDouble() < 0.75)
                {
                    person.PursueHigherEducation = true;
                }
                else
                {
                    person.PursueHigherEducation = false;
                }
                world.City.Revision++; world.City.Log(world.Clock.Now, $"{person.Name} завершил обучение в {school.Name}.");
            }
        }
        else if (person.Employment?.WorkplaceId == siteId && world.Clock.Now.TimeOfDay.TotalHours < person.Schedule.WorkEndHour)
        {
            person.Activity = ResidentActivity.Working;
            if (person.Employment.LastAttendanceDate != world.Clock.Now.Date)
            { person.Employment.LastAttendanceDate = world.Clock.Now.Date; person.Employment.DaysWorked++; }
        }
    }
}
