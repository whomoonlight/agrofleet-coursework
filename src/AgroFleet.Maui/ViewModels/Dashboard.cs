using System.Collections.ObjectModel;
using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgroFleet.Maui.ViewModels;

public sealed record Metric(string Label, string Value, string Detail, string Tint, IAsyncRelayCommand? Action = null)
{
    public Color Accent => Color.FromArgb(Tint);
}
public sealed record ChartBar(string Label, string Value, double Width);
public sealed record FleetSlice(int Count, string Color);

public sealed partial class Dashboard(Workspace vm) : ObservableObject
{
    [ObservableProperty] private string status = "";
    [ObservableProperty] private string mode = "";
    [ObservableProperty] private FleetSlice[] slices = [];
    public ObservableCollection<Metric> Metrics { get; } = [];
    public ObservableCollection<Metric> Notices { get; } = [];
    public ObservableCollection<ChartBar> MonthlyCosts { get; } = [];
    public ObservableCollection<ChartBar> CostCategories { get; } = [];
    public ObservableCollection<ChartBar> Downtime { get; } = [];

    [RelayCommand]
    private async Task Refresh()
    {
        try
        {
            await vm.Refresh();
            var state = vm.State;
            var today = vm.Today;
            Mode = vm.IsDemo ? "Учебная база · данные на устройстве" : $"Серверный режим · версия {state.Revision}";
            var result = Analytics.Calculate(state, today);
            var jobs = Analytics.WorkPlan(state, today);
            int overdue = jobs.Count(x => x.Plan?.Urgency == Urgency.Overdue);
            int dueSoon = jobs.Count(x => x.Plan?.Urgency is Urgency.Due or Urgency.Approaching);
            Slices = [new(result.Ready, "#258465"), new(result.Repair, "#B34239"), new(result.Service, "#C07A24")];
            Replace(Metrics,
            [
                Indicator("Машин в парке", result.Total.ToString(), "Активная техника", "#2872AE", "equipment"),
                Indicator("Исправны", result.Ready.ToString(), "Готовы к эксплуатации", "#258465", "equipment", "Исправна"),
                Indicator("Готовность", result.Readiness?.ToString("P0") ?? "—", "Исправные / активные", "#258465", "analytics"),
                Indicator("В ремонте", result.Repair.ToString(), "Машины с ремонтом", "#B34239", "repairs"),
                Indicator("Просрочено ТО", overdue.ToString(), "Превышен регламентный порог", "#B34239", "maintenance", "Просроченные"),
                Indicator("Ближайшее ТО", dueSoon.ToString(), "Срок близко или уже наступил", "#C07A24", "maintenance", "Ближайшие"),
                Indicator("Расходы за месяц", $"{result.MonthCost/100m:N0} ₽", "По данным учёта", "#2872AE", "analytics"),
                Indicator("Запчасти у минимума", result.LowStock.ToString(), "По доступному остатку", "#C07A24", "stock", "Низкий остаток")
            ]);
            var recommendations = Recommendations.Build(state, today);
            var important = new[] { "План ТО", "Ремонт", "Склад", "Техника" }
                .SelectMany(section => recommendations.Where(x => x.Section == section).Take(2))
                .OrderByDescending(x => x.Priority);
            Replace(Notices, important.Select(x => new Metric(x.Title, x.Evidence, x.Action,
                x.Priority switch { RecommendationPriority.Critical => "#B34239", RecommendationPriority.Warning => "#C07A24", _ => "#2872AE" },
                new AsyncRelayCommand(() => OpenRecommendation(x)))));
            var period = PeriodAnalytics.Calculate(state, today.AddMonths(-5), today, today);
            Replace(MonthlyCosts, Bars(period.Months.Select(x => (x.Month, x.Kopecks)), value => $"{value/100m:N0} ₽"));
            Replace(CostCategories, Bars(period.Categories.Take(5).Select(x => (x.Label, x.Kopecks)), value => $"{value/100m:N0} ₽"));
            var machines = state.Machines.ToDictionary(x => x.Id);
            var downtime = state.Repairs.Where(x => x.Started.HasValue && x.Status != RepairStatus.Cancelled)
                .GroupBy(x => x.MachineId)
                .Select(g => (Machine: machines.GetValueOrDefault(g.Key)?.Inventory ?? "—",
                    Hours: PeriodAnalytics.Calculate(state, today.AddMonths(-5), today, today, new HashSet<Guid> { g.Key }).DowntimeHours))
                .Where(x => x.Hours > 0).OrderByDescending(x => x.Hours).Take(4);
            Replace(Downtime, Bars(downtime.Select(x => (x.Machine, (long)Math.Round(x.Hours))), value => $"{value:N0} ч"));
            Status = Notices.Count == 0 ? "На данный момент срочных событий нет." : "";
        }
        catch (Exception e) { Status = Workspace.Explain(e); }
    }

    private static Metric Indicator(string name, string value, string detail, string color, string route, string? filter = null) =>
        new(name, value, detail, color, new AsyncRelayCommand(() => ((AppShell)Shell.Current).OpenSection(route, filter)));

    private Task OpenRecommendation(Recommendation item) => item.Section switch
    {
        "План ТО" when item.EntityId is Guid work => vm.OpenWork(work),
        "Ремонт" when item.EntityId is Guid repair => vm.OpenRepair(repair),
        "Склад" when item.EntityId is Guid part => vm.OpenPart(part),
        "Техника" when item.EntityId is Guid machine => vm.OpenPassport(machine),
        _ => Task.CompletedTask
    };

    private static IEnumerable<ChartBar> Bars(IEnumerable<(string Name, long Amount)> source, Func<long, string> format)
    {
        var items = source.ToArray();
        long maximum = items.Select(x => x.Amount).DefaultIfEmpty().Max();
        return items.Select(x => new ChartBar(x.Name, format(x.Amount), maximum > 0 ? Math.Max(0, 144d * x.Amount / maximum) : 0));
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    public Task Appearing() => Refresh();
}
