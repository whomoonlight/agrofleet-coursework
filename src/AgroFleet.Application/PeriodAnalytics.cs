using AgroFleet.Domain;

namespace AgroFleet.Application;

public sealed record ExpenseBreakdown(string Label,long Kopecks);
public sealed record PeriodSummary(decimal Fuel,decimal Hours,decimal Area,long Cost,decimal? LitersPerHour,
    decimal? LitersPerHectare,decimal? RublesPerHour,decimal? RublesPerHectare,int Completed,int Overdue,int Repairs,
    decimal DowntimeHours,decimal? Readiness,long? DowntimeCost,long PlannedService,long ActualService,
    decimal? ScheduleCompliance,IReadOnlyList<ExpenseBreakdown> Categories,IReadOnlyList<ExpenseBreakdown> Machines,
    IReadOnlyList<CostMonth> Months);

public static class PeriodAnalytics
{
    public static PeriodSummary Calculate(Fleet f,DateOnly from,DateOnly to,DateOnly today, IReadOnlySet<Guid>? machineIds = null)
    {
        if (from>to || to>=DateOnly.MaxValue) throw new RuleViolation("Проверьте границы периода.");
        var final=to<today ? to : today;
        bool InPeriod(DateOnly day)=>day>=from && day<=final;
        bool Selected(Guid id) => machineIds is null || machineIds.Contains(id);
        var usage=f.Usage.Where(x=>Selected(x.MachineId) && InPeriod(DateOnly.FromDateTime(x.End))).ToArray();
        decimal fuel=usage.Sum(u=>u.FuelLiters), hours=usage.Sum(u=>u.EndHours-u.StartHours), area=usage.Sum(u=>u.Area);
        var costs=Analytics.CostEntries(f).Where(x=>InPeriod(x.Day) && (machineIds is null || x.Machine is Guid id && Selected(id))).ToArray();
        long total=costs.Sum(x=>x.Kopecks);
        var works=f.Work.Where(w=>Selected(w.MachineId) && w.Completed is DateOnly date && InPeriod(date) && w.Status==WorkStatus.Completed).ToArray();
        var repairCount=f.Repairs.Count(r=>Selected(r.MachineId) && InPeriod(r.Opened));
        var active=f.Machines.Where(x=>Selected(x.Id) && x.Status!=MachineStatus.Archived && x.Commissioned<=final).ToArray();
        decimal denominator=active.Sum(m=>final>=from ? 24m*(final.DayNumber-Math.Max(from.DayNumber,m.Commissioned.DayNumber)+1) : 0);
        var outages=f.Repairs.Where(r=>Selected(r.MachineId) && r.Status!=RepairStatus.Cancelled && r.Started.HasValue && r.Started<=final &&
            (r.Closed ?? today)>=from).GroupBy(x=>x.MachineId).ToDictionary(x=>x.Key,x=>x.ToArray());
        var idleHours=active.Sum(machine=>outages.TryGetValue(machine.Id,out var orders) ?
            Idle(orders,from>machine.Commissioned?from:machine.Commissioned,final,today) : 0m);
        var scheduling=works.Where(x=>x.Assigned.HasValue).ToArray();
        var toIds=f.Machines.ToDictionary(x=>x.Id);
        long estimated=works.Sum(w=>w.PlannedCost ?? f.Rules.Find(r=>r.Id==w.RuleId)?.PlannedCost ?? 0L);
        long workParts=f.Stock.Where(s=>s.Delta<0 && s.WorkId.HasValue && works.Any(w=>w.Id==s.WorkId)).Sum(s=>s.Cost);
        return new(fuel,hours,area,total,FuelAccounting.ConsumptionPerHour(fuel,hours),Divide(fuel,area),Divide(total/100m,hours),Divide(total/100m,area),
            works.Length,Analytics.WorkPlan(f,today).Count(x=>Selected(x.Work.MachineId) && x.Plan?.Urgency==Urgency.Overdue),
            repairCount,idleHours,denominator>0 && outages.Count>0 ? Divide(denominator-idleHours,denominator) : null,
            f.Policy.DowntimeKopecksPerHour>0 ? checked((long)Math.Round(idleHours*f.Policy.DowntimeKopecksPerHour)) : null,
            estimated,works.Sum(w=>w.Cost)+workParts,Divide(scheduling.Count(x=>x.Completed<=x.Assigned),scheduling.Length),
            costs.GroupBy(x=>x.Category).Select(g=>new ExpenseBreakdown(g.Key,g.Sum(x=>x.Kopecks))).OrderByDescending(x=>x.Kopecks).ToArray(),
            costs.Where(x=>x.Machine.HasValue).GroupBy(x=>x.Machine!.Value)
                .Select(g=>new ExpenseBreakdown(toIds.GetValueOrDefault(g.Key)?.Inventory ?? "—",g.Sum(x=>x.Kopecks)))
                .OrderByDescending(x=>x.Kopecks).ToArray(),
            costs.GroupBy(x=>x.Day.ToString("yyyy-MM")).Select(g=>new CostMonth(g.Key,g.Sum(x=>x.Kopecks))).OrderBy(x=>x.Month).ToArray());
    }

    private static decimal? Divide(decimal a,decimal b) => b>0 ? a/b : null;

    private static decimal Idle(Repair[] repairs,DateOnly from,DateOnly until,DateOnly today)
    {
        var ranges=repairs.Select(r=>(
            From:Math.Max(from.DayNumber,r.Started!.Value.DayNumber)*24m,
            To:Math.Min(until.DayNumber+1,(r.Closed ?? today).DayNumber+1)*24m,
            Start:r.Started.Value.DayNumber*24m, Measured:r.DowntimeHours))
            .Select(r=>(r.From,To:r.Measured is decimal m ? Math.Min(r.To,r.Start+m) : r.To))
            .Where(x=>x.To>x.From).OrderBy(x=>x.From);
        decimal sum=0,end=0;
        foreach (var range in ranges)
        {
            sum+=Math.Max(0,range.To-Math.Max(end,range.From));
            end=Math.Max(end,range.To);
        }
        return sum;
    }
}
