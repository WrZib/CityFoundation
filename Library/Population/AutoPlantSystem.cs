using Library.Models;
using Library.Simulation;
using Library.Transport;
using System;
using System.Linq;

namespace Library.Population;

public sealed class AutoPlantSystem : ISimulationSystem
{
    private DateTime _lastCheckDate = DateTime.MinValue;

    public void Update(World world, TimeSpan gameTimeStep)
    {

        if (world.Clock.Now.Date == _lastCheckDate) return;
        _lastCheckDate = world.Clock.Now.Date;

        bool hasAutoPlant = world.City.Buildings.Any(b => b.Kind == BuildingKind.AutoPlant);
        if (!hasAutoPlant) return;


        var candidates = world.City.Residents
            .Where(r => r.IsAlive && r.OwnedVehicleId == null && r.AgeAt(world.Clock.Now) >= 18)
            .ToList();

        if (candidates.Count == 0) return; 


        if (world.City.RandomDouble() > 0.40) return;

        int randomIndex = (int)(world.City.RandomDouble() * candidates.Count);
        var luckyResident = candidates[randomIndex];

        var newCar = new Vehicle
        {
            Id = world.City.NewId(),
            Kind = VehicleKind.Car,
            OwnerResidentId = luckyResident.Id,
            Position = luckyResident.Position,
            MaximumSpeedKmH = 60 
        };

        luckyResident.OwnedVehicleId = newCar.Id;
        world.City.Vehicles.Add(newCar);

        world.City.Log(world.Clock.Now, $"Житель {luckyResident.Name} приобрёл автомобиль");
    }
}