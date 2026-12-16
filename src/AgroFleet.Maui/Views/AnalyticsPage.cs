using AgroFleet.Application;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class AnalyticsPage : ContentPage
{
    public AnalyticsPage(Workspace vm)
    {
        Title = "Аналитика";
        var months = Analytics.Costs(vm.State).TakeLast(12).ToArray();
        var summary = Analytics.Calculate(vm.State,vm.Today);
        var dashboard = new VerticalStackLayout { Padding = 20, Spacing = 14 };
        dashboard.Children.Add(new Label { Text = "Расходы по месяцам", FontSize = 25, FontAttributes = FontAttributes.Bold });
        dashboard.Children.Add(new Label { Text = "Эксплуатация, работы и списанные запчасти, ₽" });
        long maximum = months.Select(x => x.Kopecks).DefaultIfEmpty(0).Max();
        foreach (var m in months.Reverse())
        {
            dashboard.Children.Add(new Label { Text = $"{m.Month}     {m.Kopecks/100m:N2} ₽" });
            dashboard.Children.Add(new ProgressBar { Progress = maximum > 0 ? (double)m.Kopecks / maximum : 0,
                ProgressColor = Color.FromArgb("#297252"), HeightRequest = 10, AutomationId = "month-" + m.Month });
        }
        if (months.Length == 0) dashboard.Children.Add(new Label { Text = "За выбранный период нет расходов." });
        dashboard.Children.Add(new Label { Text = $"Техническая готовность     {summary.Readiness?.ToString("P0") ?? "—"}", FontSize = 20 });
        dashboard.Children.Add(new Label { Text = $"{summary.Ready} исправных из {summary.Total} активных" });
        Content = new ScrollView { Content = dashboard };
    }
}
