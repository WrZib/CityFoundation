using Library.Models;
using Library.Population;
using Library.Simulation;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public class ResidentTests
{
    [Fact]
    public void ResidentsReachWorkAndSchoolThenReturnHome()
    {
        var city = new TestCity(7.49); var engine = city.Engine();
        engine.AdvanceGameTime(TimeSpan.FromHours(1));
        Assert.Equal(city.Work.Id, city.Father.CurrentBuildingId);
        Assert.Equal(city.Work.Id, city.Mother.CurrentBuildingId);
        Assert.Equal(city.School.Id, city.Child.CurrentBuildingId);
        Assert.Equal(ResidentActivity.Working, city.Father.Activity);
        Assert.Equal(ResidentActivity.Studying, city.Child.Activity);
        Assert.Equal(1, city.Father.Employment!.DaysWorked);
        Assert.Equal(1, city.Child.Education.StudyDays);
        engine.AdvanceGameTime(TimeSpan.FromHours(9.5));
        Assert.All(city.World.City.Residents, r => Assert.Equal(city.Home.Id, r.CurrentBuildingId));
        Assert.Equal(city.Home.Id, city.Car.CurrentBuildingId);
    }

    [Fact]
    public void CarAndPedestrianMoveContinuouslyAtDifferentSpeeds()
    {
        var city = new TestCity(); var engine = city.Engine();
        var start = city.Father.Position;
        engine.AdvanceGameTime(TimeSpan.FromSeconds(3));
        Assert.True(city.Father.Position.X > city.Mother.Position.X);
        Assert.True(city.Mother.Position.X > start.X);
        Assert.Null(city.Father.CurrentBuildingId);
        Assert.True(city.Car.Journey!.SegmentProgressMeters > 0);
        Assert.Equal(city.Car.Position, city.Father.Position);
    }

    [Fact]
    public void JobCapacityAndEducationAreRespected()
    {
        var city = new TestCity();
        new PopulationService().SettleFamily(city.World, city.Home.Id);
        city.Work.Capacity = 1; city.Work.RequiredEducation = EducationLevel.Higher;
        PopulationSystem.AssignActivities(city.World);
        Assert.DoesNotContain(city.World.City.Residents, r => r.Employment != null);
        city.Mother.Education.Level = EducationLevel.Higher;
        PopulationSystem.AssignActivities(city.World);
        Assert.Equal(city.Mother.Id, Assert.Single(city.World.City.Residents, r => r.Employment != null).Id);
        Assert.DoesNotContain(city.World.City.Residents, r => r.AgeAt(city.World.Clock.Now) < 18 && r.Employment != null);
    }

    [Fact]
    public void HousingCapacityRejectsAdditionalFamilyWithoutPartialMutation()
    {
        var city = new TestCity(); var service = new PopulationService();
        service.SettleFamily(city.World, city.Home.Id);
        Assert.Throws<InvalidOperationException>(() => service.SettleFamily(city.World, city.Home.Id));
        Assert.Equal(8, city.World.City.Residents.Count);
        Assert.Equal(2, city.World.City.Households.Count);
    }

    [Fact]
    public void EducationRequiresAttendanceAndGraduationReleasesPlace()
    {
        var city = new TestCity(8); city.School.StudyDaysRequired = 2;
        var engine = city.Engine(); engine.AdvanceGameTime(TimeSpan.FromSeconds(1));
        Assert.Equal(0, city.Child.Education.StudyDays);
        engine.AdvanceGameTime(TimeSpan.FromMinutes(30));
        Assert.Equal(1, city.Child.Education.StudyDays);
        engine.AdvanceGameTime(TimeSpan.FromDays(1));
        Assert.Equal(EducationLevel.Secondary, city.Child.Education.Level);
        Assert.Null(city.Child.Education.SchoolId);
    }

    [Fact]
    public void WeekendsAndRetirementDoNotTriggerWorkTrips()
    {
        var city = new TestCity(8); city.World.Clock = GameClock.Restore(TimeSpan.FromHours(8).Ticks, 0, 1, false);
        city.World.City.LastDemographyDate = city.World.Clock.Now.Date;
        city.Father.BirthDate = city.World.Clock.Now.Date.AddYears(-66);
        var engine = city.Engine(); engine.AdvanceGameTime(TimeSpan.FromMinutes(10));
        Assert.All(city.World.City.Residents, p => Assert.Equal(city.Home.Id, p.CurrentBuildingId));
        Assert.Null(city.Father.Employment);
        Assert.Equal(ResidentActivity.Retired, city.Father.Activity);
    }

    [Fact]
    public void BirthCreatesResidentWithFamilyAndParents()
    {
        var city = new TestCity(23.9999);
        city.Family.ExpectedBirthDate = city.World.Clock.Now.Date.AddDays(1);
        city.Engine().AdvanceGameTime(TimeSpan.FromSeconds(2));
        Assert.Equal(1, city.World.City.Births);
        var baby = Assert.Single(city.World.City.Residents, r => r.AgeAt(city.World.Clock.Now) == 0);
        Assert.Equal(city.Family.Id, baby.HouseholdId);
        Assert.Equal(2, baby.ParentIds.Count);
        Assert.Contains(baby.Id, city.Family.MemberIds);
        Assert.Equal(city.Home.Id, baby.CurrentBuildingId);
    }

    [Fact]
    public void FullHomePreventsBirthAndDeathReleasesAssignments()
    {
        var city = new TestCity(23.9999); city.Home.Capacity = 4;
        city.Family.ExpectedBirthDate = city.World.Clock.Now.Date.AddDays(1);
        city.Engine().AdvanceGameTime(TimeSpan.FromSeconds(2));
        Assert.Equal(0, city.World.City.Births);
        city.Father.BirthDate = city.World.Clock.Now.Date.AddYears(-100);
        PopulationSystem.AssignActivities(city.World);
        city.Engine().AdvanceGameTime(TimeSpan.FromDays(1));
        Assert.False(city.Father.IsAlive);
        Assert.Equal(1, city.World.City.Deaths);
        Assert.Null(city.Father.Employment);
        Assert.Null(city.Car.OwnerResidentId);
    }

    [Fact]
    public void PregnancyStartsOnlyForEligibleFamilyAndProducesBirthWhenDue()
    {
        var city = new TestCity(23.9999); city.World.City.Demography.BirthChancePerFamilyPerDay = 1;
        city.World.City.Demography.PregnancyDays = 2;
        city.Engine().AdvanceGameTime(TimeSpan.FromSeconds(2));
        Assert.Equal(city.World.Clock.Now.Date.AddDays(2), city.Family.ExpectedBirthDate);
        city.Engine().AdvanceGameTime(TimeSpan.FromDays(2));
        Assert.Equal(1, city.World.City.Births);
    }

    [Fact]
    public void RemovingHomeAndWorkProducesVisibleProblemsWithoutCrashing()
    {
        var city = new TestCity(); PopulationSystem.AssignActivities(city.World);
        var builder = new CityBuildingService(); builder.Remove(city.World, city.Work.Id); builder.Remove(city.World, city.Home.Id);
        city.Engine().AdvanceGameTime(TimeSpan.FromSeconds(2));
        Assert.Null(city.Father.Employment);
        Assert.Null(city.Family.HomeId);
        Assert.Equal(ResidentActivity.Blocked, city.Father.Activity);
        Assert.NotEmpty(city.Father.Problem);
    }
}
