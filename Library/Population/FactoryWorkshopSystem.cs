using System;
using System.Linq;
using Library.Finance;
using Library.Models;
using Library.Simulation;

namespace Library.Population;

public sealed class FactoryWorkshopSystem : ISimulationSystem
{
    // сколько денег приносит один цех в день
    private const decimal DailyIncomePerWorkshop = 500m;

    private DateTime _lastCheckDate = DateTime.MinValue;

    public void Update(World world, TimeSpan gameTimeStep)
    {

        if (world.Clock.Now.Date == _lastCheckDate) return;
        _lastCheckDate = world.Clock.Now.Date;


        int workshopCount = world.City.Buildings.Count(b => b.Kind == BuildingKind.FactoryWorkshop);
        if (workshopCount == 0) return;


        decimal totalIncome = workshopCount * DailyIncomePerWorkshop;


        var financeService = new FinanceService();
        financeService.AddIncome(
            world.City.Finance,
            totalIncome,
            $"Доход от {workshopCount} цех(а/ов) завода",
            world.Clock.Now);


        world.City.Log(world.Clock.Now, $"Цеха завода принесли в бюджет {totalIncome:N0} ₽ ({DailyIncomePerWorkshop:N0} ₽ за каждый).");
    }
}