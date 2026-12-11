using Library.Models;
using Library.Population;
using Library.Simulation;

namespace Library.Education;

public sealed class EducationSystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        var state = world.City.Education;
        var today = world.Clock.Now.Date;

        if (state.LastProcessedDate == today) return;
        state.LastProcessedDate = today;

        if (today.DayOfYear % 90 == 0)
        {
            ProcessDropouts(world);
        }
    }

    private void ProcessDropouts(World world)
    {
        var facilities = world.City.Education.Facilities;
        if (facilities.Count == 0) return;

        foreach (var facility in facilities)
        {
            //Ищем всех учеников этой школы
            var students = world.City.Residents
                .Where(r => r.IsAlive && r.Education.SchoolId == facility.BuildingId)
                .ToList();

            if (students.Count == 0) continue;

            if (world.City.RandomDouble() > 0.1) continue;

            //Отчисляем от 1 до 5 учеников
            int dropoutsCount = 1 + (int)(world.City.NextRandom() % 5);
            dropoutsCount = Math.Min(dropoutsCount, students.Count);

            for (int i = 0; i < dropoutsCount; i++)
            {
                int index = (int)(world.City.NextRandom() % (uint)students.Count);
                var student = students[index];
                students.RemoveAt(index);

                student.Education.StudyDays = 0;
                student.Education.SchoolId = null;

                EducationFacilityService.Record(world, facility, $"{student.Name} отчислен(а) за неуспеваемость.");
                world.City.Log(world.Clock.Now, $"Отчисление: {student.Name} из {CityBuildingService.Find(world, facility.BuildingId)?.Name}.");
            }

            world.City.Education.Touch();
        }
    }
}