using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class AnalyticsPage : ContentPage
{
    private readonly Workspace vm;
    private readonly DatePicker first;
    private readonly DatePicker last;
    private readonly Picker categories = new() { Title = "Категория" };
    private readonly Picker machinePicker = new() { Title = "Машина", ItemDisplayBinding = new Binding(nameof(Choice.Name)) };
    private readonly VerticalStackLayout details = new() { Spacing = 8 };
    private bool ready;

    public AnalyticsPage(Workspace vm)
    {
        this.vm = vm;
        Title = "Аналитика";
        first = new DatePicker { Date = vm.Today.AddMonths(-6).ToDateTime(TimeOnly.MinValue), Format = "dd.MM.yyyy" };
        last = new DatePicker { Date = vm.Today.ToDateTime(TimeOnly.MinValue), Format = "dd.MM.yyyy" };
        var body = new VerticalStackLayout { Padding = 22, Spacing = 10 };
        body.Children.Add(new Label { Text = "Аналитика эксплуатации", FontSize = 25, FontAttributes = FontAttributes.Bold });
        body.Children.Add(new HorizontalStackLayout { Spacing = 8,
            Children = { new Label { Text = "С" }, first, new Label { Text = "По" }, last } });
        body.Children.Add(categories);
        body.Children.Add(machinePicker);
        body.Children.Add(MachinePassportPage.Action("Обновить данные", Refresh));
        body.Children.Add(details);
        Content = new ScrollView { Content = body };
        categories.SelectedIndexChanged += (_, _) => SetMachines();
        machinePicker.SelectedIndexChanged += (_, _) => Render();
        first.DateSelected += (_, _) => Render();
        last.DateSelected += (_, _) => Render();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Refresh();
    }

    private async Task Refresh()
    {
        try
        {
            await vm.Refresh();
            ready = false;
            var preferred = categories.SelectedItem;
            categories.ItemsSource = new[] { "Все категории" }.Concat(vm.State.Machines.Select(x => x.Category)
                .Distinct().Order()).ToArray();
            categories.SelectedItem = categories.ItemsSource.Contains(preferred) ? preferred : categories.ItemsSource[0];
            ready = true;
            SetMachines();
        }
        catch (Exception e)
        {
            details.Children.Clear();
            Row(Workspace.Explain(e));
        }
    }

    private IEnumerable<Machine> MatchingCategory() => vm.State.Machines.Where(x =>
        categories.SelectedIndex <= 0 || Equals(categories.SelectedItem, x.Category));

    private void SetMachines()
    {
        if (!ready) return;
        ready = false;
        Guid? preferred = (machinePicker.SelectedItem as Choice)?.Id;
        var options = new[] { new Choice(Guid.Empty, "Все машины") }.Concat(MatchingCategory().OrderBy(x => x.Inventory)
            .Select(x => new Choice(x.Id, $"{x.Inventory} · {x.Model}"))).ToArray();
        machinePicker.ItemsSource = options;
        machinePicker.SelectedItem = options.FirstOrDefault(x => x.Id == preferred) ?? options[0];
        ready = true;
        Render();
    }

    private void Render()
    {
        if (!ready) return;
        details.Children.Clear();
        if (first.Date is not DateTime start || last.Date is not DateTime end || start > end ||
            DateOnly.FromDateTime(end) == DateOnly.MaxValue)
        {
            Row("Укажите допустимое начало и окончание периода.");
            return;
        }

        var chosen = (machinePicker.SelectedItem as Choice)?.Id ?? Guid.Empty;
        var matching = MatchingCategory().Where(x => chosen == Guid.Empty || chosen == x.Id).ToArray();
        var ids = matching.Select(x => x.Id).ToHashSet();
        bool narrowed = chosen != Guid.Empty || categories.SelectedIndex > 0;
        var from = DateOnly.FromDateTime(start);
        var to = DateOnly.FromDateTime(end);
        var period = PeriodAnalytics.Calculate(vm.State, from, to, vm.Today, narrowed ? ids : null);
        var active = matching.Where(x => x.Status != MachineStatus.Archived).ToArray();
        int serviceable = active.Count(x => x.Status == MachineStatus.Ready);
        var currentReadiness = active.Length > 0 ? (decimal?)serviceable / active.Length : null;
        long fuelCost = vm.State.Expenses.Where(x => ids.Contains(x.MachineId) && x.FuelLiters > 0 &&
            x.Day >= from && x.Day <= to && x.Day <= vm.Today).Sum(x => x.Amount);
        long repairCost = vm.State.Repairs.Where(x => ids.Contains(x.MachineId) && x.Status == RepairStatus.Closed &&
            x.Closed >= from && x.Closed <= to && x.Closed <= vm.Today).Sum(x => x.Cost);

        Heading("Состояние и работы");
        Row($"Исправны {serviceable} из {active.Length} · готовность сейчас {currentReadiness?.ToString("P0") ?? "—"}");
        Row($"Готовность за период по учтённым простоям: {period.Readiness?.ToString("P1") ?? "—"}");
        Row($"ТО выполнено: {period.Completed} · просрочено сейчас: {period.Overdue} · ремонтных заявок за период: {period.Repairs}");
        Row($"Учтённый простой: {period.DowntimeHours:N1} ч · стоимость: {(period.DowntimeCost is long d ? Rub(d) : "тариф не задан")}");
        Row($"Выполнено в срок: {period.ScheduleCompliance?.ToString("P0") ?? "—"}");
        Heading("Эксплуатация и затраты");
        Row($"Всего: {Rub(period.Cost)} · обслуживание: {Rub(period.ActualService)} · работы по ремонту: {Rub(repairCost)} · ГСМ: {Rub(fuelCost)}");
        Row($"Израсходовано {period.Fuel:N1} л · наработка {period.Hours:N1} мч · обработано {period.Area:N1} га");
        Row($"Расход {Measure(period.LitersPerHour)} л/мч · стоимость {Measure(period.RublesPerHour)} ₽/мч");
        Heading("Расходы по месяцам");
        long max = period.Months.Select(x => x.Kopecks).DefaultIfEmpty().Max();
        foreach (var m in period.Months)
        {
            Row($"{m.Month} · {Rub(m.Kopecks)}");
            details.Children.Add(new ProgressBar { Progress = max > 0 ? (double)m.Kopecks / max : 0,
                ProgressColor = Color.FromArgb("#297F66"), HeightRequest = 5, MaximumWidthRequest = 480,
                HorizontalOptions = LayoutOptions.Fill });
        }
        if (period.Months.Count == 0) Row("За выбранный период расходов нет.");
        Heading("Категории затрат");
        foreach (var row in period.Categories) Row($"{row.Label} · {Rub(row.Kopecks)}");
        if (period.Categories.Count == 0) Row("Нет затрат для разбивки.");
        Heading("Наиболее затратная техника");
        foreach (var row in period.Machines.Take(10)) Row($"{row.Label} · {Rub(row.Kopecks)}");
        if (period.Machines.Count == 0) Row("Нет затрат по выбранным машинам.");
    }

    private void Heading(string label) => details.Children.Add(new Label {
        Text = label, FontSize = 18, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 7, 0, 0) });
    private void Row(string label) => details.Children.Add(new Label { Text = label });
    private static string Rub(long n) => $"{n / 100m:N2} ₽";
    private static string Measure(decimal? n) => n?.ToString("N2") ?? "—";
}
