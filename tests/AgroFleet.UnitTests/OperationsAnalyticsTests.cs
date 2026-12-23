using AgroFleet.Application;
using AgroFleet.Domain;
using Xunit;

namespace AgroFleet.UnitTests;

public sealed class OperationsAnalyticsTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);

    [Fact]
    public void FuelRoundsToKopecksAndDoesNotDivideByUnknownHours()
    {
        Assert.Equal(638L, FuelAccounting.Amount(2.55m, 250));
        Assert.Null(FuelAccounting.ConsumptionPerHour(40m, 0m));
        Assert.Equal(8m, FuelAccounting.ConsumptionPerHour(40m, 5m));
        Assert.Throws<RuleViolation>(() => FuelAccounting.Amount(-1, 200));
    }

    [Fact]
    public void FilteredAnalyticsUsesOnlySelectedMachines()
    {
        var fleet = FleetDemo.Create(Today);
        Guid machine = fleet.Machines.First().Id;
        var chosen = new HashSet<Guid> { machine };
        var first = Today.AddMonths(-6);
        var summary = PeriodAnalytics.Calculate(fleet, first, Today, Today, chosen);
        var usage = fleet.Usage.Where(x => x.MachineId == machine && DateOnly.FromDateTime(x.End) >= first &&
            DateOnly.FromDateTime(x.End) <= Today);
        Assert.Equal(usage.Sum(x => x.FuelLiters), summary.Fuel);
        Assert.Equal(Analytics.CostEntries(fleet).Where(x => x.Machine == machine &&
            x.Day >= first && x.Day <= Today).Sum(x => x.Kopecks), summary.Cost);
        Assert.All(summary.Machines, entry => Assert.Equal(fleet.Machines.First().Inventory, entry.Label));
    }

    [Fact]
    public void RecommendationsUseFreeStockAfterReservations()
    {
        var fleet = new Fleet();
        var part = new Part(Guid.NewGuid(), "Ф-1", "Фильтр", "шт.", 4, 2, 100, null);
        fleet.Parts.Add(part);
        fleet.Reservations.Add(new(Guid.NewGuid(), part.Id, 3, Guid.NewGuid(), false));

        var recommendation = Assert.Single(Recommendations.Build(fleet, Today));
        Assert.Equal(part.Id, recommendation.EntityId);
        Assert.Contains("Доступно 1", recommendation.Evidence);
    }

    [Fact]
    public void CsvEscapesSeparatorsQuotesAndFormulaLikeText()
    {
        using var output = new StringWriter();
        Reports.WriteCsv(output, new FleetReport("Тест", ["Название", "Число"],
            [[ "ремонт; \"А\"", 1.5m ], [ "=текст", 2 ]]));
        Assert.Contains("\"ремонт; \"\"А\"\"\";\"1.5\"", output.ToString());
        Assert.Contains("\"'=текст\";\"2\"", output.ToString());
    }
}
