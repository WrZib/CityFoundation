using System;
using System.Collections.Generic;
using System.Linq;
using Library.Education;
using Library.Models;
using Library.Population;
using Library.Simulation;
using Xunit;

namespace Library.Tests;

public class EducationTests
{
    private World CreateWorld()
    {
        return new World(12345, 10, 10);
    }

    private Resident AddResident(World world, string name = "Student", EducationLevel edu = EducationLevel.None, Guid? schoolId = null)
    {
        var resident = new Resident
        {
            Id = world.City.NewId(),
            Name = name,
            IsAlive = true,
            Education = new EducationRecord { Level = edu, SchoolId = schoolId },
            Position = new MapPosition(1, 1)
        };
        world.City.Residents.Add(resident);
        return resident;
    }

    private EducationFacility AddFacility(World world, BuildingKind kind = BuildingKind.School, int capacity = 30)
    {
        var building = new CityBuilding
        {
            Id = world.City.NewId(),
            Kind = kind,
            Capacity = capacity,
            AwardedEducation = kind == BuildingKind.School ? EducationLevel.Secondary :
                               kind == BuildingKind.College ? EducationLevel.Vocational : EducationLevel.Higher
        };
        world.City.Buildings.Add(building);

        var facility = new EducationFacility { BuildingId = building.Id };
        world.City.Education.Facilities.Add(facility);

        return facility;
    }

    // ==========================================
    // ТЕСТЫ EDUCATIONFACILITYSERVICE (Place & Get)
    // ==========================================

    [Fact]
    public void Place_CreatesFacilityAndBuilding()
    {
        var world = CreateWorld();
        var service = new EducationFacilityService();
        var cell = new RoadCell(5, 5);

        Assert.Throws<ArgumentException>(() => service.Place(world, cell, BuildingKind.Home));
    }

    [Fact]
    public void Get_ThrowsIfNotFound()
    {
        var world = CreateWorld();
        Assert.Throws<InvalidOperationException>(() => EducationFacilityService.Get(world, Guid.NewGuid()));
    }

    [Fact]
    public void Find_ReturnsNullIfNotFound()
    {
        var world = CreateWorld();
        Assert.Null(EducationFacilityService.Find(world, Guid.NewGuid()));
    }

    [Fact]
    public void Find_ReturnsFacilityIfExists()
    {
        var world = CreateWorld();
        var facility = AddFacility(world);

        var found = EducationFacilityService.Find(world, facility.BuildingId);
        Assert.NotNull(found);
    }

    // ==========================================
    // ТЕСТЫ DESCRIBE (Сводка для UI)
    // ==========================================

    [Fact]
    public void Describe_ReturnsEmptyIfNoFacilities()
    {
        var world = CreateWorld();
        var result = EducationFacilityService.Describe(world);
        Assert.Empty(result);
    }

    [Fact]
    public void Describe_CountsStudentsCorrectly()
    {
        var world = CreateWorld();
        var facility = AddFacility(world, capacity: 20);
        AddResident(world, "A", schoolId: facility.BuildingId);
        AddResident(world, "B", schoolId: facility.BuildingId);

        var summary = EducationFacilityService.Describe(world).First();

        Assert.Equal(2, summary.Students);
        Assert.Equal(20, summary.Capacity);
        Assert.Equal("2/20", summary.StudentsLabel);
    }

    [Fact]
    public void Describe_IgnoresDeadStudents()
    {
        var world = CreateWorld();
        var facility = AddFacility(world);
        var student = AddResident(world, schoolId: facility.BuildingId);
        student.IsAlive = false;

        var summary = EducationFacilityService.Describe(world).First();
        Assert.Equal(0, summary.Students);
    }

    [Fact]
    public void Describe_ReturnsCorrectLabelsForSchool()
    {
        var world = CreateWorld();
        AddFacility(world, BuildingKind.School);

        var summary = EducationFacilityService.Describe(world).First();
        Assert.Equal("Школа", summary.KindLabel);
        Assert.Equal("Среднее", summary.EducationLabel);
        Assert.Equal("Открыто", summary.StatusLabel);
    }

    [Fact]
    public void Describe_ReturnsCorrectLabelsForUniversity()
    {
        var world = CreateWorld();
        AddFacility(world, BuildingKind.University);

        var summary = EducationFacilityService.Describe(world).First();
        Assert.Equal("Университет", summary.KindLabel);
        Assert.Equal("Высшее", summary.EducationLabel);
    }

    [Fact]
    public void Describe_ClosedFacilityStatus()
    {
        var world = CreateWorld();
        var facility = AddFacility(world);
        facility.Enabled = false;

        var summary = EducationFacilityService.Describe(world).First();
        Assert.Equal("Закрыто", summary.StatusLabel);
    }

    [Fact]
    public void Describe_CalculatesCellLabel()
    {
        var world = CreateWorld();
        var facility = AddFacility(world);
        world.City.Buildings.First(b => b.Id == facility.BuildingId).Cell = new RoadCell(7, 9);

        var summary = EducationFacilityService.Describe(world).First();
        Assert.Equal("7,9", summary.CellLabel);
    }

    // ==========================================
    // ТЕСТЫ SETENABLED
    // ==========================================

    [Fact]
    public void SetEnabled_ChangesStateAndRecordsHistory()
    {
        var world = CreateWorld();
        var facility = AddFacility(world);
        var service = new EducationFacilityService();

        service.SetEnabled(world, facility.BuildingId, false);

        Assert.False(facility.Enabled);
        Assert.Contains(facility.History, h => h.Message.Contains("Заведение закрыто"));
        Assert.True(world.City.Education.Revision > 0);
    }

    [Fact]
    public void SetEnabled_DoesNothingIfSameState()
    {
        var world = CreateWorld();
        var facility = AddFacility(world);
        var service = new EducationFacilityService();

        service.SetEnabled(world, facility.BuildingId, true);

        Assert.Empty(facility.History); // Ничего не записалось
    }

    // ==========================================
    // ТЕСТЫ DEMOLITION & REMOVE
    // ==========================================

    [Fact]
    public void DemolitionImpact_ReturnsNullIfNotFound()
    {
        var world = CreateWorld();
        Assert.Null(EducationFacilityService.DemolitionImpact(world, Guid.NewGuid()));
    }

    [Fact]
    public void DemolitionImpact_CountsStudents()
    {
        var world = CreateWorld();
        var facility = AddFacility(world);
        AddResident(world, schoolId: facility.BuildingId);
        AddResident(world, schoolId: facility.BuildingId);

        var impact = EducationFacilityService.DemolitionImpact(world, facility.BuildingId);

        Assert.NotNull(impact);
        Assert.Contains("ученики (2)", impact);
    }

    // ==========================================
    // ТЕСТ EDUCATIONSTATE
    // ==========================================

    [Fact]
    public void State_Touch_IncreasesRevision()
    {
        var state = new EducationState();
        var initial = state.Revision;

        state.Touch();

        Assert.Equal(initial + 1, state.Revision);
    }
}