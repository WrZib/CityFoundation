using Library.Finance;
using Library.Models;
using Library.Simulation;

namespace Library.ConstructionIndustry;

//ежечасный выпуск стройматериалов и выполнение строительных проектов
public sealed class ConstructionIndustrySystem : ISimulationSystem
{
    public void Update(World world, TimeSpan gameTimeStep)
    {
        var state = world.City.ConstructionIndustry;
        long hour = world.Clock.ElapsedTicks / TimeSpan.TicksPerHour;
        if (hour <= state.LastProcessedHour) return;
        state.LastProcessedHour = hour;

        var finance = new FinanceService();
        bool changed = false;

        //производство строительных материалов
        foreach (var facility in state.Facilities.ToArray())
        {
            var building = world.City.Buildings.FirstOrDefault(b => b.Id == facility.BuildingId);
            if (building == null || !facility.Enabled) continue;
            var recipe = ConstructionCatalog.RecipeFor(facility.Type);
            if (recipe == null) continue;
            decimal expense = ConstructionCatalog.HourlyExpense(facility.Type);
            if (world.City.Finance.Balance < expense) continue;

            //число сотрудников повышает эффективность завода
            int workers = world.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == facility.BuildingId);
            double efficiency = 0.5 + 0.5 * Math.Min(1.0, workers / (double)ConstructionCatalog.RequiredStaff(facility.Type));
            double desiredOutput = recipe.OutputPerHour * efficiency;

            //склад не может быть переполнен
            double stock = state.Materials.GetValueOrDefault(recipe.Output);
            desiredOutput = Math.Min(desiredOutput, Math.Max(0, ConstructionCatalog.WarehouseCapacity - stock));
            if (desiredOutput <= 0.0001) continue;

            //проверяем, хватает ли исходных материалов
            double scale = 1;
            foreach (var input in recipe.InputsPerHour)
            {
                double need = input.Value * efficiency;
                if (need <= 0) continue;
                double available = state.Materials.GetValueOrDefault(input.Key);
                scale = Math.Min(scale, available / need);
            }
            if (scale <= 0) continue;
            double output = desiredOutput * Math.Min(1, scale);
            if (output <= 0.0001) continue;

            //списываем сырьё пропорционально выпуску
            foreach (var input in recipe.InputsPerHour)
            {
                double used = input.Value * efficiency * (output / desiredOutput);
                state.Materials[input.Key] = Math.Max(0, state.Materials.GetValueOrDefault(input.Key) - used);
            }
            state.Materials[recipe.Output] = state.Materials.GetValueOrDefault(recipe.Output) + output;

            finance.AddExpense(world.City.Finance, expense, $"Содержание: {building.Name}", world.Clock.Now);
            facility.ProducedTotal += output;
            state.TotalProduced += output;
            changed = true;
        }

        //строительные организации выполняют проекты
        double work = 0;
        foreach (var facility in state.Facilities.Where(f => f.Type == ConstructionFacilityType.ConstructionCompany && f.Enabled))
        {
            var building = world.City.Buildings.FirstOrDefault(b => b.Id == facility.BuildingId);
            if (building == null) continue;
            int workers = world.City.Residents.Count(r => r.IsAlive && r.Employment?.WorkplaceId == facility.BuildingId);
            double efficiency = 0.5 + 0.5 * Math.Min(1.0, workers / (double)ConstructionCatalog.RequiredStaff(facility.Type));
            work += ConstructionCatalog.WorkPerCompanyPerHour * efficiency;
        }
        if (work > 0)
        {
            foreach (var project in state.Projects.Where(p => p.Status == ConstructionProjectStatus.InProgress))
            {
                if (work <= 0) break;
                double left = project.RequiredWork - project.Progress;
                double applied = Math.Min(work, Math.Max(0, left));
                project.Progress += applied;
                work -= applied;
                changed = true;
                if (project.Progress + 0.0001 >= project.RequiredWork)
                {
                    project.Progress = project.RequiredWork;
                    project.Status = ConstructionProjectStatus.Completed;
                    project.CompletedAt = world.Clock.Now;
                    state.ProjectsCompleted++;
                    if (project.Reward > 0)
                        finance.AddIncome(world.City.Finance, project.Reward,
                            $"Сдача проекта: {project.Name}", world.Clock.Now);
                    ConstructionIndustryService.AddHistory(state, world.Clock.Now, "Проект",
                        $"Проект «{project.Name}» сдан. Доход: {project.Reward:N0} ₽.");
                    world.City.Log(world.Clock.Now, $"Сдан строительный проект: {project.Name}.");
                }
            }
        }
        if (changed) state.Touch();
    }
}
