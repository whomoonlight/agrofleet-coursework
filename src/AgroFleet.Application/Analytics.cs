using AgroFleet.Domain;

namespace AgroFleet.Application;

public sealed record Summary(int Total, int Ready, int Repair, int Service, decimal Hours, int Upcoming,
    int Overdue, int OpenRepairs, int LowStock, long MonthCost, decimal? Readiness);
public sealed record CostMonth(string Month, long Kopecks);
public sealed record CostEntry(DateOnly Day, Guid? Machine, string Category, long Kopecks);
public sealed record PlannedWork(Work Work, string Machine, Plan? Plan);

public static class Analytics
{
    public static List<PlannedWork> WorkPlan(Fleet f, DateOnly today)
    {
        var planner = new MaintenancePlanningService();
        var machines = f.Machines.ToDictionary(x => x.Id);
        var rules = f.Rules.ToDictionary(x => x.Id);
        return f.Work.Select(w =>
        {
            var m = machines[w.MachineId];
            var plan = w.Status is WorkStatus.Scheduled or WorkStatus.InProgress &&
                w.RuleId is Guid id && rules.TryGetValue(id, out var r) ? planner.Calculate(f,m,r,today) : null;
            return new PlannedWork(w, m.Inventory + " · " + m.Model, plan);
        }).OrderByDescending(w => w.Plan?.Urgency).ThenBy(w => w.Work.Assigned ?? w.Plan?.Forecast).ToList();
    }

    public static Summary Calculate(Fleet f, DateOnly today)
    {
        var active = f.Machines.Where(x => x.Status != MachineStatus.Archived).ToArray();
        var ready = active.Count(x => x.Status == MachineStatus.Ready);
        var jobs = WorkPlan(f,today);
        string month = today.ToString("yyyy-MM");
        return new(active.Length, ready, active.Count(x => x.Status == MachineStatus.Repair),
            active.Count(x => x.Status == MachineStatus.Service), active.Sum(f.Hours),
            jobs.Count(x => x.Plan?.Urgency == Urgency.Approaching),
            jobs.Count(x => x.Plan?.Urgency is Urgency.Overdue or Urgency.Due),
            f.Repairs.Count(x=>x.Active), f.Parts.Count(x => f.Available(x) <= x.Minimum),
            Costs(f).FirstOrDefault(x => x.Month == month)?.Kopecks ?? 0,
            active.Length == 0 ? null : (decimal)ready / active.Length);
    }

    public static IEnumerable<CostEntry> CostEntries(Fleet f)
    {
        var work = f.Work.ToDictionary(x => x.Id);
        var repairs = f.Repairs.ToDictionary(x => x.Id);
        return f.Expenses.Select(x => new CostEntry(x.Day,x.MachineId,x.Category,x.Amount))
            .Concat(f.Work.Where(x => x.Completed != null).Select(x => new CostEntry(x.Completed!.Value,x.MachineId,"ТО",x.Cost)))
            .Concat(f.Repairs.Where(x => x.Status==RepairStatus.Closed && x.Closed != null).Select(x => new CostEntry(x.Closed!.Value,x.MachineId,"Ремонт",x.Cost)))
            .Concat(f.Stock.Where(x => x.Delta < 0).Select(x => new CostEntry(x.Day,
                x.WorkId is Guid w ? work.GetValueOrDefault(w)?.MachineId : x.RepairId is Guid r ? repairs.GetValueOrDefault(r)?.MachineId : null,
                "Запчасти",x.Cost)));
    }

    public static IReadOnlyList<CostMonth> Costs(Fleet f) => CostEntries(f)
        .GroupBy(x => x.Day.ToString("yyyy-MM"))
        .Select(g => new CostMonth(g.Key, g.Sum(x => x.Kopecks))).OrderBy(x => x.Month).ToArray();
}
