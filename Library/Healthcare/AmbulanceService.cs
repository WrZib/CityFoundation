using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Transport;

namespace Library.Healthcare;

public sealed class AmbulanceService
{
    public static MedicalCall RequestCall(World world, Guid patientResidentId, RoadCell position, CallSeverity severity)
    {
        var patient = world.City.Residents.FirstOrDefault(r => r.Id == patientResidentId && r.IsAlive)
            ?? throw new InvalidOperationException("Выберите живого жителя для вызова.");

        var call = new MedicalCall
        {
            Id = world.City.NewId(),
            PatientResidentId = patientResidentId,
            Position = position,
            Severity = severity,
            Status = CallStatus.Pending,
            CreatedAt = world.Clock.Now,

            Deadline = world.Clock.Now.AddMinutes(severity switch
            {
                CallSeverity.Resuscitation => 15,
                CallSeverity.Emergency => 30,
                _ => 60
            })
        };

        world.City.Healthcare.Calls.Add(call);
        world.City.Log(world.Clock.Now, $"Вызов скорой: {patient.Name}, тяжесть: {HealthcareCatalog.SeverityName(severity)}.");
        world.City.Healthcare.Touch();
        return call;
    }

    public static void Advance(World world)
    {
        var state = world.City.Healthcare;

        foreach (var call in state.Calls.Where(c => !c.Terminal).ToList())
        {
            if (call.Deadline.HasValue && world.Clock.Now > call.Deadline.Value &&
                call.Status is CallStatus.Pending or CallStatus.Assigned or CallStatus.OnTheWay)
            {
                var patient = world.City.Residents.FirstOrDefault(r => r.Id == call.PatientResidentId);
                if (patient != null && patient.IsAlive)
                {
                    patient.IsAlive = false;
                    patient.Activity = ResidentActivity.Deceased;
                    PersonnelService.Release(world, patient, "Смерть до прибытия скорой");

                    if (patient.CurrentVehicleId is { } riding)
                        world.City.Vehicles.FirstOrDefault(v => v.Id == riding)?.PassengerIds.Remove(patient.Id);
                    patient.CurrentVehicleId = null;
                    foreach (var car in world.City.Vehicles.Where(v => v.OwnerResidentId == patient.Id))
                    { car.Journey = null; car.OwnerResidentId = null; }

                    world.City.Deaths++;
                    world.City.Revision++;

                    world.City.Log(world.Clock.Now, $"{patient.Name} скончался до прибытия скорой помощи.");
                    call.Status = CallStatus.Cancelled;
                    call.FinishedAt = world.Clock.Now;

                    var crew = state.Crews.FirstOrDefault(c => c.CurrentCallId == call.Id);
                    if (crew != null)
                    {
                        var vehicle = world.City.Vehicles.First(v => v.Id == crew.VehicleId);
                        SendCrewHome(world, crew, vehicle);
                    }
                }
            }
        }

        // 2. Обработка активных бригад (движение делает TrafficSystem!)
        var activeCrews = state.Crews.Where(c => c.Status != CrewStatus.NotOnCall).ToList();
        foreach (var crew in activeCrews)
        {
            AdvanceCrew(world, crew);
        }
    }

    private static void AssignCrew(World world, AmbulanceCrew crew, MedicalCall call)
    {
        call.Status = CallStatus.Assigned;
        crew.Status = CrewStatus.OnTheWay;
        crew.CurrentCallId = call.Id;

        var vehicle = world.City.Vehicles.First(v => v.Id == crew.VehicleId);
        var facility = MedicalFacilityService.Get(world, crew.FacilityId);
        var building = world.City.Buildings.First(b => b.Id == facility.BuildingId);

        // Создаем Journey от больницы до места вызова
        var route = new RoutePlanner().Find(world, building.Entrance, call.Position, TravelMode.Vehicle, vehicle.MaximumSpeedKmH);

        vehicle.Journey = new Journey
        {
            DestinationBuildingId = Guid.Empty, // Едем на точку, а не в здание
            Mode = TravelMode.Vehicle,
            Route = route.Cells.ToList(),
            Status = route.Cells.Count > 0 ? JourneyStatus.Moving : JourneyStatus.Blocked,
            Problem = route.Cells.Count == 0 ? "Нет пути до места вызова" : ""
        };

        MedicalFacilityService.Record(world, facility, "Бригада выехала на вызов.");
        world.City.Healthcare.Touch();
    }

    private static void AdvanceCrew(World world, AmbulanceCrew crew)
    {
        var call = world.City.Healthcare.Calls.FirstOrDefault(c => c.Id == crew.CurrentCallId);
        var vehicle = world.City.Vehicles.FirstOrDefault(v => v.Id == crew.VehicleId);
        if (call == null || vehicle == null) return;

        switch (crew.Status)
        {
            case CrewStatus.OnTheWay:
                if (vehicle.Journey == null || vehicle.Journey.IsFinished || vehicle.Journey.Status == JourneyStatus.Blocked)
                {
                    crew.Status = CrewStatus.OnCall;
                    crew.Position = call.Position;
                    call.Status = CallStatus.OnHome;
                    MedicalFacilityService.Record(world, MedicalFacilityService.Get(world, crew.FacilityId), "Бригада прибыла на место.");
                    world.City.Healthcare.Touch();
                }
                break;

            case CrewStatus.OnCall:
                var patient = world.City.Residents.FirstOrDefault(r => r.Id == call.PatientResidentId);

                if (patient == null || !patient.IsAlive)
                {
                    call.Status = CallStatus.Cancelled;
                    SendCrewHome(world, crew, vehicle);
                    break;
                }

                if (call.Severity == CallSeverity.Resuscitation || call.Severity == CallSeverity.Emergency)
                {
                    crew.Status = CrewStatus.Transporting;
                    call.Status = CallStatus.Transporting;

                    if (!vehicle.PassengerIds.Contains(patient.Id)) vehicle.PassengerIds.Add(patient.Id);

                    var facility = MedicalFacilityService.Get(world, crew.FacilityId);
                    var building = world.City.Buildings.First(b => b.Id == facility.BuildingId);

                    var route = new RoutePlanner().Find(world, call.Position, building.Entrance, TravelMode.Vehicle, vehicle.MaximumSpeedKmH);

                    vehicle.Journey = new Journey
                    {
                        DestinationBuildingId = building.Id,
                        Mode = TravelMode.Vehicle,
                        Route = route.Cells.ToList(),
                        Status = route.Cells.Count > 0 ? JourneyStatus.Moving : JourneyStatus.Blocked,
                        Problem = route.Cells.Count == 0 ? "Нет пути до больницы" : ""
                    };
                    MedicalFacilityService.Record(world, facility, "Бригада везёт пациента в больницу.");
                }
                else
                {
                    call.Status = CallStatus.Resolved;
                    call.FinishedAt = world.Clock.Now;
                    SendCrewHome(world, crew, vehicle);
                }
                world.City.Healthcare.Touch();
                break;

            case CrewStatus.Transporting:
                if (vehicle.Journey == null || vehicle.Journey.IsFinished || vehicle.Journey.Status == JourneyStatus.Blocked)
                {
                    var patientInCar = world.City.Residents.FirstOrDefault(r => r.Id == call.PatientResidentId);
                    if (patientInCar != null && patientInCar.IsAlive)
                    {
                        PatientService.AdmitEmergency(world, crew.FacilityId, patientInCar.Id);
                        vehicle.PassengerIds.Remove(patientInCar.Id);
                        patientInCar.Position = MapPosition.Center(world.City.Buildings.First(b => b.Id == crew.FacilityId).Entrance);
                    }

                    call.Status = CallStatus.Delivered;
                    call.FinishedAt = world.Clock.Now;
                    SendCrewHome(world, crew, vehicle);
                    MedicalFacilityService.Record(world, MedicalFacilityService.Get(world, crew.FacilityId), "Бригада сдала пациента.");
                }
                break;

            case CrewStatus.CrewReturn:
                if (vehicle.Journey == null || vehicle.Journey.IsFinished || vehicle.Journey.Status == JourneyStatus.Blocked)
                {
                    crew.Status = CrewStatus.NotOnCall;
                    crew.CurrentCallId = null;
                    vehicle.CurrentBuildingId = crew.FacilityId;

                    var facility = MedicalFacilityService.Get(world, crew.FacilityId);
                    var building = world.City.Buildings.First(b => b.Id == facility.BuildingId);
                    vehicle.Position = MapPosition.Center(building.Entrance);

                    world.City.Healthcare.Touch();
                }
                break;
        }
    }

    private static void SendCrewHome(World world, AmbulanceCrew crew, Vehicle vehicle)
    {
        crew.Status = CrewStatus.CrewReturn;
        var facility = MedicalFacilityService.Get(world, crew.FacilityId);
        var building = world.City.Buildings.First(b => b.Id == facility.BuildingId);

        var route = new RoutePlanner().Find(world, new RoadCell((int)vehicle.Position.X, (int)vehicle.Position.Y), building.Entrance, TravelMode.Vehicle, vehicle.MaximumSpeedKmH);

        vehicle.Journey = new Journey
        {
            DestinationBuildingId = building.Id,
            Mode = TravelMode.Vehicle,
            Route = route.Cells.ToList(),
            Status = route.Cells.Count > 0 ? JourneyStatus.Moving : JourneyStatus.Blocked,
            Problem = route.Cells.Count == 0 ? "Нет пути домой" : ""
        };
    }
}