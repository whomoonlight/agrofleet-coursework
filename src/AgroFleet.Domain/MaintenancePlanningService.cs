namespace AgroFleet.Domain;

public sealed record Plan(decimal? HourLimit, decimal? HourRemaining, decimal? KmLimit, decimal? KmRemaining,
    DateOnly? CalendarLimit, DateOnly? Forecast, Urgency Urgency);

public sealed class MaintenancePlanningService
{
    public bool Applies(Rule rule, Machine machine) =>
        (rule.Category == "" || rule.Category == machine.Category) &&
        (rule.Model == "" || string.Equals(rule.Model, machine.Model, StringComparison.OrdinalIgnoreCase));

    public Plan Calculate(Fleet state, Machine machine, Rule rule, DateOnly today, int? averagingDays = null)
    {
        int window = averagingDays ?? state.Policy.AveragingDays;
        if (window is < 2 or > 366) throw new RuleViolation("Период прогноза должен быть от 2 до 366 дней.");
        var last = state.Work.Where(w => w.MachineId == machine.Id && w.RuleId == rule.Id &&
                w.Status == WorkStatus.Completed && w.Completed <= today)
            .OrderByDescending(w => w.Completed).ThenByDescending(w => w.CompletionHours).FirstOrDefault();
        var baselineDate = last?.Completed ?? machine.Commissioned;
        decimal? hourLimit = (last?.CompletionHours ?? machine.InitialHours) + rule.Hours;
        decimal? kmLimit = (last?.CompletionKm ?? machine.InitialKm) + rule.Kilometers;
        var remainingHours = hourLimit - state.Hours(machine);
        var remainingKm = kmLimit - state.Kilometers(machine);
        var deadline = Earlier(rule.Days is int days ? baselineDate.AddDays(days) : null,
            SeasonalDate(rule, baselineDate, last is not null));

        var logs = state.Usage.Where(u => u.MachineId == machine.Id &&
            DateOnly.FromDateTime(u.End) > today.AddDays(-window) &&
            DateOnly.FromDateTime(u.End) <= today).ToArray();
        var observed = logs.Select(u => u.End.Date).Distinct().Count();
        var forecast = deadline;
        if (remainingHours <= 0 || remainingKm <= 0) forecast = Earlier(forecast, today);
        if (observed >= 2)
        {
            forecast = Earlier(forecast, Predict(remainingHours, logs.Sum(u => u.EndHours - u.StartHours) / window, today));
            forecast = Earlier(forecast, Predict(remainingKm, logs.Sum(u => u.Kilometers) / window, today));
        }
        var fraction = state.Policy.WarningPercent / 100m;
        var urgency = remainingHours < 0 || remainingKm < 0 || deadline < today ? Urgency.Overdue
            : remainingHours == 0 || remainingKm == 0 || deadline == today ? Urgency.Due
            : remainingHours <= rule.Hours * fraction || remainingKm <= rule.Kilometers * fraction ||
              forecast <= today.AddDays(state.Policy.WarningDays) ? Urgency.Approaching : Urgency.Normal;
        return new(hourLimit, remainingHours, kmLimit, remainingKm, deadline, forecast, urgency);
    }

    private static DateOnly? SeasonalDate(Rule rule, DateOnly baseline, bool completed)
    {
        if (rule.SeasonMonth is not int m || rule.SeasonDay is not int d) return null;
        static DateOnly InYear(int year, int month, int day) =>
            new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
        var date = InYear(baseline.Year, m, d);
        return date < baseline || (completed && date == baseline) ? InYear(baseline.Year + 1, m, d) : date;
    }

    private static DateOnly? Predict(decimal? remaining, decimal average, DateOnly today)
    {
        if (remaining is not > 0 || average <= 0) return null;
        var ceil = Math.Ceiling(remaining.Value / average);
        return ceil <= DateOnly.MaxValue.DayNumber - today.DayNumber ? today.AddDays((int)ceil) : null;
    }

    private static DateOnly? Earlier(DateOnly? a, DateOnly? b) =>
        a is null ? b : b is null || a <= b ? a : b;
}
