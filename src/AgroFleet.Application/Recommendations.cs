using AgroFleet.Domain;

namespace AgroFleet.Application;

public enum RecommendationPriority { Information, Warning, Critical }

public sealed record Recommendation(RecommendationPriority Priority, string Title, string Evidence, string Action,
    string Section, Guid? EntityId = null);

public static class Recommendations
{
    public static IReadOnlyList<Recommendation> Build(Fleet fleet, DateOnly today)
    {
        var result = new List<Recommendation>();
        var machines = fleet.Machines.ToDictionary(x => x.Id);

        foreach (var job in Analytics.WorkPlan(fleet, today).Where(x => x.Plan?.Urgency is
                     Urgency.Approaching or Urgency.Due or Urgency.Overdue))
        {
            var urgency = job.Plan!.Urgency;
            var evidence = string.Join(" · ", new[]
            {
                job.Work.Title,
                job.Plan.HourLimit is decimal hours ? $"порог {hours:0.#} мч" : null,
                job.Plan.CalendarLimit is DateOnly day ? $"срок {day:dd.MM.yyyy}" : null
            }.OfType<string>());
            result.Add(new(urgency == Urgency.Overdue ? RecommendationPriority.Critical : RecommendationPriority.Warning,
                job.Machine, evidence, urgency == Urgency.Approaching ? "Согласовать ближайшее окно для обслуживания" :
                "Открыть задачу ТО и назначить исполнителя", "План ТО", job.Work.Id));
        }

        foreach (var repair in fleet.Repairs.Where(x => x.Active && (today.DayNumber - x.Opened.DayNumber) >= 7))
        {
            var days = today.DayNumber - repair.Opened.DayNumber;
            var inventory = machines.GetValueOrDefault(repair.MachineId)?.Inventory ?? "—";
            result.Add(new(repair.Severity is RepairSeverity.High or RepairSeverity.Urgent
                    ? RecommendationPriority.Critical : RecommendationPriority.Warning,
                $"Ремонт {inventory} открыт {days} дн.", repair.Description,
                "Проверить срок ремонта и наличие деталей", "Ремонт", repair.Id));
        }

        foreach (var part in fleet.Parts.Where(x => fleet.Available(x) <= x.Minimum))
        {
            var available = fleet.Available(part);
            result.Add(new(available == 0 ? RecommendationPriority.Critical : RecommendationPriority.Warning,
                $"{part.Code} · {part.Name}", $"Доступно {available} {part.Unit} при минимуме {part.Minimum}",
                "Проверить резервы и пополнить запас", "Склад", part.Id));
        }

        var since = today.AddMonths(-1);
        var costByMachine = Analytics.CostEntries(fleet)
            .Where(x => x.Machine.HasValue && x.Day >= since && x.Day <= today)
            .GroupBy(x => x.Machine!.Value).ToDictionary(x => x.Key, x => x.Sum(y => y.Kopecks));
        foreach (var category in fleet.Machines.Where(x => x.Status != MachineStatus.Archived && costByMachine.ContainsKey(x.Id))
                     .GroupBy(x => x.Category))
        {
            var comparable = category.ToArray();
            if (comparable.Length < 3) continue;
            foreach (var machine in comparable)
            {
                var value = costByMachine[machine.Id];
                var average = comparable.Where(x => x.Id != machine.Id).Average(x => (decimal)costByMachine[x.Id]);
                if (average <= 0 || value < average * 1.5m) continue;
                result.Add(new(RecommendationPriority.Information, $"Повышенные расходы · {machine.Inventory}",
                    $"{value / 100m:N0} ₽ за месяц · среднее по другим машинам категории {average / 100m:N0} ₽",
                    "Сопоставить затраты с наработкой и историей ремонтов", "Техника", machine.Id));
            }
        }

        return result.OrderByDescending(x => x.Priority).ToArray();
    }
}
