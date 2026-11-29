using Library.Integration;
using Library.Models;
using Library.Personnel;
using Library.Population;
using Library.Simulation;
using Xunit;

namespace Library.Tests;

public class PersonnelTests
{
    [Fact]
    public void StructureUsesOneOrganizationAndProtectsDependencies()
    {
        var city = new TestCity();
        var service = new PersonnelService();
        var world = city.World;
        var group = service.CreateAssociation(world, "Объединение");
        var org = service.CreateOrganization(world, "Организация", group.Id);
        var site = service.AttachSite(world, org.Id, city.Work.Id);
        var department = service.CreateDepartment(world, org.Id, "Департамент");
        var division = service.CreateDivision(world, department.Id, "Отдел");
        var job = service.CreateJob(world, org.Id, "Технолог", JobRole.Technologist, EducationLevel.Secondary);
        var seat = service.CreatePosition(world, site.Id, division.Id, job.Id);
        service.EditStructure(world, StructureKind.Association, group.Id, "Новое название");
        Assert.Equal("Новое название", Assert.Single(world.City.Personnel.Associations).Name);
        Assert.Equal(group.Id, Assert.Single(world.City.Personnel.Organizations).AssociationId);
        Assert.Equal(department.Id, Assert.Single(world.City.Personnel.Divisions).DepartmentId);
        Assert.Equal(division.Id, seat.DivisionId);
        Assert.Equal(job.Id, seat.JobId);
        Assert.Throws<InvalidOperationException>(() => service.DeleteStructure(world, StructureKind.Organization, org.Id));
        Assert.Throws<InvalidOperationException>(() => service.DeleteStructure(world, StructureKind.Division, division.Id));

        var other = service.CreateOrganization(world, "Другая организация");
        var foreignJob = service.CreateJob(world, other.Id, "Чужая должность", JobRole.General, EducationLevel.None);
        Assert.Throws<InvalidOperationException>(() => service.CreatePosition(world, site.Id, division.Id, foreignJob.Id));
        Assert.Single(world.City.Personnel.Positions);
    }

    [Theory]
    [InlineData(17, false)]
    [InlineData(18, true)]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void HiringChecksWorkingAge(int age, bool eligible)
    {
        var city = new TestCity();
        var (service, seat, _) = Staff(city);
        city.Father.BirthDate = city.World.Clock.Now.Date.AddYears(-age);
        if (eligible)
        {
            service.Hire(city.World, city.Father.Id, seat.Id);
            Assert.Equal(seat.Id, city.Father.Employment!.StaffPositionId);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => service.Hire(city.World, city.Father.Id, seat.Id));
            Assert.Null(city.Father.Employment);
        }
    }

    [Fact]
    public void QualificationsStudyVacancyAndBuildingLimitRejectWithoutMutatingContract()
    {
        var city = new TestCity();
        city.Work.Capacity = 1;
        var (service, seat, org) = Staff(city, EducationLevel.Higher);
        var world = city.World;
        var qualifications = Assert.Single(world.City.Personnel.Jobs);
        Assert.Throws<InvalidOperationException>(() => service.Hire(world, city.Father.Id, seat.Id));
        Assert.Null(city.Father.Employment);
        city.Father.Education.Level = EducationLevel.Higher;
        city.Father.Education.SchoolId = city.School.Id;
        Assert.Throws<InvalidOperationException>(() => service.Hire(world, city.Father.Id, seat.Id));
        city.Father.Education.SchoolId = null;
        service.SetVacancy(world, seat.Id, false, true);
        Assert.Throws<InvalidOperationException>(() => service.Hire(world, city.Father.Id, seat.Id));
        Assert.False(Assert.Single(world.City.Personnel.Vacancies).AutoFill);
        service.SetVacancy(world, seat.Id, true, false);
        service.Hire(world, city.Father.Id, seat.Id);
        Assert.Throws<InvalidOperationException>(() => service.Hire(world, city.Father.Id, seat.Id));
        Assert.Throws<InvalidOperationException>(() => service.CreatePosition(world, seat.SiteId, seat.DivisionId, qualifications.Id));
        Assert.Throws<InvalidOperationException>(() => service.DeleteStructure(world, StructureKind.Seat, seat.Id));
        var summary = service.Describe(world, org.Id);
        Assert.Equal(1, summary.Occupied);
        Assert.Equal(100, summary.StaffingPercent);
        Assert.Single(world.City.Personnel.History);
    }

    [Fact]
    public void AutomaticHiringHonorsOpenPolicyAndDismissalStopsImmediateReturn()
    {
        var city = new TestCity();
        var (service, seat, org) = Staff(city);
        var world = city.World;
        PopulationSystem.AssignActivities(world);
        Assert.DoesNotContain(world.City.Residents, r => r.Employment?.WorkplaceId == city.Work.Id);

        service.SetVacancy(world, seat.Id, true, true);
        PopulationSystem.AssignActivities(world);
        PopulationSystem.AssignActivities(world);
        var worker = Assert.Single(world.City.Residents, r => r.Employment?.StaffPositionId == seat.Id);
        Assert.Equal(EmploymentSource.Automatic, worker.Employment!.Source);
        Assert.Single(world.City.Personnel.History);
        service.Dismiss(world, worker.Id);
        PopulationSystem.AssignActivities(world);
        Assert.Null(worker.Employment);
        Assert.Equal(1, service.Describe(world, org.Id).Open);
        Assert.False(Assert.Single(world.City.Personnel.Vacancies).AutoFill);
        Assert.Equal(PersonnelAction.Released, world.City.Personnel.History.Last().Action);
    }

    [Fact]
    public void TransferIsAtomicAndRetainsAttendanceOnlyOnSameWorkplace()
    {
        var city = new TestCity();
        var (service, seat, organization) = Staff(city);
        var world = city.World;
        service.Hire(world, city.Father.Id, seat.Id);
        var contract = city.Father.Employment!;
        contract.DaysWorked = 5;
        contract.LastAttendanceDate = world.Clock.Now.Date;
        var department = service.CreateDepartment(world, organization.Id, "Второй департамент");
        var division = service.CreateDivision(world, department.Id, "Второй отдел");
        var second = service.CreatePosition(world, seat.SiteId, division.Id, seat.JobId);
        Assert.Throws<InvalidOperationException>(() => service.Transfer(world, city.Father.Id, second.Id));
        Assert.Same(contract, city.Father.Employment);
        Assert.Equal(seat.Id, contract.StaffPositionId);
        service.SetVacancy(world, second.Id, true, false);
        var interrupted = world.Roads.Single(r => r.Cell.X == 50);
        world.Roads.Remove(interrupted);
        world.RebuildRoadNetwork();
        service.Transfer(world, city.Father.Id, second.Id);
        Assert.Same(contract, city.Father.Employment);
        Assert.Equal(5, contract.DaysWorked);

        world.Roads.Add(interrupted);
        world.RebuildRoadNetwork();
        var other = new CityBuildingService().Place(world, new(60, 11), BuildingKind.Workplace);
        var site = service.AttachSite(world, organization.Id, other.Id);
        var third = service.CreatePosition(world, site.Id, division.Id, seat.JobId);
        service.SetVacancy(world, third.Id, true, false);
        service.Transfer(world, city.Father.Id, third.Id);
        Assert.Equal(other.Id, city.Father.Employment!.WorkplaceId);
        Assert.Equal(0, city.Father.Employment.DaysWorked);
        Assert.Null(city.Father.Employment.LastAttendanceDate);
        Assert.Equal(2, world.City.Personnel.History.Count(e => e.Action == PersonnelAction.Transferred));
    }

    [Fact]
    public void OccupiedWorkplaceIsAdoptedWithoutDiscardingContracts()
    {
        var city = new TestCity();
        PopulationSystem.AssignActivities(city.World);
        var world = city.World;
        var original = city.Father.Employment!;
        original.DaysWorked = 7;
        original.LastAttendanceDate = world.Clock.Now.Date;
        var service = new PersonnelService();
        var org = service.CreateOrganization(world, "Организация");
        city.Work.Capacity = 1;
        Assert.Throws<InvalidOperationException>(() => service.AttachSite(world, org.Id, city.Work.Id));
        Assert.Empty(world.City.Personnel.Sites);
        Assert.Null(original.StaffPositionId);
        city.Work.Capacity = 2;

        var site = service.AttachSite(world, org.Id, city.Work.Id);
        Assert.Equal(city.Work.Id, site.BuildingId);
        Assert.Same(original, city.Father.Employment);
        Assert.Equal(7, original.DaysWorked);
        Assert.Equal(world.Clock.Now.Date, original.LastAttendanceDate);
        Assert.Equal(EmploymentSource.Existing, original.Source);
        Assert.Equal(2, service.Describe(world, org.Id).Occupied);
        Assert.Equal(2, world.City.Personnel.History.Count(e => e.Action == PersonnelAction.Adopted));
    }

    [Fact]
    public void ManualAssignmentSurvivesHourAndRoadRevisionUntilDemolition()
    {
        var city = new TestCity();
        var (service, seat, _) = Staff(city);
        var world = city.World;
        service.Hire(world, city.Father.Id, seat.Id);
        var contract = city.Father.Employment;
        world.Roads.RemoveAll(r => r.Cell.X == 50);
        world.RebuildRoadNetwork();
        city.Engine().AdvanceGameTime(TimeSpan.FromHours(1));
        PopulationSystem.AssignActivities(world);
        Assert.Same(contract, city.Father.Employment);
        Assert.NotEqual(ResidentActivity.Working, city.Father.Activity);
        Assert.Single(world.City.Personnel.History);

        new CityBuildingService().Remove(world, city.Work.Id);
        Assert.Null(city.Father.Employment);
        Assert.Empty(world.City.Personnel.Positions);
        Assert.Empty(world.City.Personnel.Vacancies);
        Assert.Equal("Снос предприятия", world.City.Personnel.History.Last().Reason);
    }

    [Fact]
    public void ManualAssignmentSurvivesAutomaticEnrollmentWithAvailableUniversity()
    {
        var city = new TestCity();
        var (service, seat, organization) = Staff(city);
        var world = city.World;
        var worker = city.Father;
        worker.PursueHigherEducation = true;
        PlaceUniversity(world);
        service.Hire(world, worker.Id, seat.Id);
        var contract = Assert.IsType<EmploymentRecord>(worker.Employment);
        var hire = Assert.Single(world.City.Personnel.History);

        PopulationSystem.AssignActivities(world);
        PopulationSystem.AssignActivities(world);

        Assert.Null(worker.Education.SchoolId);
        Assert.True(worker.PursueHigherEducation);
        Assert.Same(contract, worker.Employment);
        Assert.Equal(EmploymentSource.Manual, contract.Source);
        Assert.Equal(worker.Id, Assert.Single(service.Describe(world, organization.Id).Seats).Worker?.Id);
        Assert.Equal(hire, Assert.Single(world.City.Personnel.History));
    }

    [Fact]
    public void AutomaticStaffAssignmentStillYieldsToAutomaticEnrollment()
    {
        var city = new TestCity();
        var (service, seat, _) = Staff(city);
        var world = city.World;
        service.SetVacancy(world, seat.Id, true, true);
        PopulationSystem.AssignActivities(world);
        var worker = Assert.Single(world.City.Residents, r => r.Employment?.StaffPositionId == seat.Id);
        Assert.Equal(EmploymentSource.Automatic, worker.Employment!.Source);
        worker.PursueHigherEducation = true;
        var university = PlaceUniversity(world);

        PopulationSystem.AssignActivities(world);
        PopulationSystem.AssignActivities(world);

        Assert.Equal(university.Id, worker.Education.SchoolId);
        Assert.Null(worker.Employment);
        var release = Assert.Single(world.City.Personnel.History, e => e.ResidentId == worker.Id && e.Action == PersonnelAction.Released);
        Assert.Equal("Зачисление на обучение", release.Reason);
    }

    [Fact]
    public void OrdinaryEmploymentStillYieldsToAutomaticEnrollment()
    {
        var city = new TestCity();
        var world = city.World;
        var worker = city.Father;
        PopulationSystem.AssignActivities(world);
        var contract = Assert.IsType<EmploymentRecord>(worker.Employment);
        Assert.Equal(city.Work.Id, contract.WorkplaceId);
        Assert.Equal(EmploymentSource.Ordinary, contract.Source);
        worker.PursueHigherEducation = true;
        var university = PlaceUniversity(world);

        PopulationSystem.AssignActivities(world);
        PopulationSystem.AssignActivities(world);

        Assert.Equal(university.Id, worker.Education.SchoolId);
        Assert.Null(worker.Employment);
        Assert.Empty(world.City.Personnel.History);
    }

    [Fact]
    public void ExistingEnrollmentReleasesManualAssignmentExactlyOnce()
    {
        var city = new TestCity();
        var (service, seat, organization) = Staff(city);
        var world = city.World;
        var worker = city.Father;
        service.Hire(world, worker.Id, seat.Id);
        worker.PursueHigherEducation = true;
        var university = PlaceUniversity(world);
        worker.Education.SchoolId = university.Id;

        PopulationSystem.AssignActivities(world);
        PopulationSystem.AssignActivities(world);

        Assert.Equal(university.Id, worker.Education.SchoolId);
        Assert.Null(worker.Employment);
        Assert.Equal(1, service.Describe(world, organization.Id).Open);
        Assert.Collection(world.City.Personnel.History,
            hire => Assert.Equal(PersonnelAction.Hired, hire.Action),
            release =>
            {
                Assert.Equal(PersonnelAction.Released, release.Action);
                Assert.Equal(worker.Id, release.ResidentId);
                Assert.Equal("Житель зачислен на обучение.", release.Reason);
            });
    }

    [Theory]
    [InlineData("пенсионного")]
    [InlineData("обучение")]
    [InlineData("Смерть")]
    public void LifecycleReleasesExactlyOnce(string reason)
    {
        var city = new TestCity();
        var (service, seat, _) = Staff(city);
        var world = city.World;
        service.Hire(world, city.Father.Id, seat.Id);
        if (reason == "пенсионного")
            city.Father.BirthDate = world.Clock.Now.Date.AddYears(-65);
        else if (reason == "обучение")
        {
            var college = new CityBuildingService().Place(world, new(41, 11), BuildingKind.College);
            city.Father.Education.SchoolId = college.Id;
        }
        else
        {
            city.Father.BirthDate = world.Clock.Now.Date.AddYears(-100);
            world.Clock = GameClock.Restore(world.Clock.ElapsedTicks + TimeSpan.TicksPerDay, 0, 1, false);
            new DemographySystem().Update(world, TimeSpan.FromSeconds(1));
        }
        PopulationSystem.AssignActivities(world);
        PopulationSystem.AssignActivities(world);
        Assert.Null(city.Father.Employment);
        Assert.Contains(reason, Assert.Single(world.City.Personnel.History, e => e.Action == PersonnelAction.Released).Reason);
    }

    [Fact]
    public void UnmanagedAndExternalWorkplacesContinueToUsePlainEmployment()
    {
        var city = new TestCity();
        Staff(city);
        var external = new ActivitySite(Guid.NewGuid(), "Внешнее предприятие", ActivitySiteKind.Work, new(15, 10), 1);
        city.World.ActivitySites.Register(new ExternalEmployer(external));
        var ordinary = new CityBuildingService().Place(city.World, new(16, 11), BuildingKind.Workplace);
        PopulationSystem.AssignActivities(city.World);
        foreach (var id in new[] { external.Id, ordinary.Id })
        {
            var worker = Assert.Single(city.World.City.Residents, r => r.Employment?.WorkplaceId == id);
            Assert.Null(worker.Employment!.StaffPositionId);
            Assert.Equal(EmploymentSource.Ordinary, worker.Employment.Source);
        }
        Assert.Empty(city.World.City.Personnel.History);
    }

    private static CityBuilding PlaceUniversity(World world) =>
        new CityBuildingService().Place(world, new(41, 11), BuildingKind.University);

    private static (PersonnelService Service, StaffPosition Seat, Organization Organization) Staff(
        TestCity city, EducationLevel education = EducationLevel.Secondary)
    {
        var service = new PersonnelService();
        var world = city.World;
        var org = service.CreateOrganization(world, "Организация");
        var site = service.AttachSite(world, org.Id, city.Work.Id);
        var dept = service.CreateDepartment(world, org.Id, "Департамент");
        var unit = service.CreateDivision(world, dept.Id, "Отдел");
        var job = service.CreateJob(world, org.Id, "Должность", JobRole.General, education);
        var seat = service.CreatePosition(world, site.Id, unit.Id, job.Id);
        service.SetVacancy(world, seat.Id, true, false);
        return (service, seat, org);
    }

    private sealed class ExternalEmployer(ActivitySite site) : IActivitySiteProvider
    {
        public IEnumerable<ActivitySite> GetSites(World world) => [site];
    }
}
