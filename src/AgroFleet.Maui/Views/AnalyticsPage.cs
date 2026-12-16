using AgroFleet.Application;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class AnalyticsPage : ContentPage
{
    public AnalyticsPage(Workspace vm)
    {
        Title="Аналитика";
        var first=new DatePicker { Date=vm.Today.AddMonths(-6).ToDateTime(TimeOnly.MinValue),Format="dd.MM.yyyy" };
        var last=new DatePicker { Date=vm.Today.ToDateTime(TimeOnly.MinValue),Format="dd.MM.yyyy" };
        var details=new VerticalStackLayout { Spacing=10 };
        var dashboard = new VerticalStackLayout { Padding=20, Spacing=12 };
        dashboard.Children.Add(new Label { Text="Аналитика парка", FontSize=25, FontAttributes=FontAttributes.Bold });
        dashboard.Children.Add(new Label { Text="Начало периода" });
        dashboard.Children.Add(first);
        dashboard.Children.Add(new Label { Text="Конец периода" });
        dashboard.Children.Add(last);
        dashboard.Children.Add(MachinePassportPage.Action("Пересчитать",()=> { Show(); return Task.CompletedTask; }));
        dashboard.Children.Add(details);
        Content = new ScrollView { Content=dashboard };
        Show();

        void Show()
        {
            details.Children.Clear();
            if (first.Date is not DateTime start || last.Date is not DateTime end) return;
            var summary = Analytics.Calculate(vm.State,vm.Today);
            var p=PeriodAnalytics.Calculate(vm.State,DateOnly.FromDateTime(start),DateOnly.FromDateTime(end),vm.Today);
            Heading("Состояние и работы");
            Row($"Техническая готовность сейчас: {summary.Readiness?.ToString("P0") ?? "—"}");
            Row($"Готовность за период по учтённым простоям: {p.Readiness?.ToString("P1") ?? "—"}");
            Row($"Выполнено ТО в периоде: {p.Completed}. Просрочено на сегодня: {p.Overdue}. Открыто заявок в периоде: {p.Repairs}.");
            Row($"Соблюдение назначенного дня: {p.ScheduleCompliance?.ToString("P0") ?? "—"}");
            Row($"Учтённый простой: {p.DowntimeHours:N1} ч. Оценка стоимости: {(p.DowntimeCost is long d ? Rub(d) : "тариф не задан")}.");
            Heading("Эксплуатация и затраты");
            Row($"Топливо {p.Fuel:N1} л, наработка {p.Hours:N1} мч, площадь {p.Area:N1} га.");
            Row($"Расход {Measure(p.LitersPerHour)} л/мч, {Measure(p.LitersPerHectare)} л/га.");
            Row($"Затраты {Rub(p.Cost)}, {Measure(p.RublesPerHour)} ₽/мч, {Measure(p.RublesPerHectare)} ₽/га.");
            Row($"ТО план {Rub(p.PlannedService)}, факт {Rub(p.ActualService)}, отклонение {Rub(p.ActualService-p.PlannedService)}.");
            Heading("Расходы по месяцам");
            long maximum=p.Months.Select(x=>x.Kopecks).DefaultIfEmpty(0).Max();
            foreach (var m in p.Months.Reverse())
            {
                Row($"{m.Month} · {Rub(m.Kopecks)}");
                details.Children.Add(new ProgressBar { Progress=maximum>0 ? (double)m.Kopecks/maximum : 0,
                    ProgressColor=Color.FromArgb("#51A879"),HeightRequest=10 });
            }
            if (p.Months.Count==0) Row("Расходов в периоде нет.");
            Heading("Категории затрат");
            foreach (var item in p.Categories) Row($"{item.Label} · {Rub(item.Kopecks)}");
            Heading("Наиболее затратная техника");
            foreach (var item in p.Machines.Take(10)) Row($"{item.Label} · {Rub(item.Kopecks)}");
        }

        void Heading(string label)=>details.Children.Add(new Label {Text=label,FontSize=19,FontAttributes=FontAttributes.Bold});
        void Row(string label)=>details.Children.Add(new Label {Text=label});
        static string Rub(long n)=>$"{n/100m:N2} ₽";
        static string Measure(decimal? n)=>n?.ToString("N2") ?? "—";
    }
}
