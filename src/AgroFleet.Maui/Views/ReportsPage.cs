using System.Text;
using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.Services;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class ReportsPage : ContentPage
{
    public ReportsPage(Workspace vm)
    {
        Title = "Отчёты";
        var kind = new Picker { ItemsSource = Reports.Names, SelectedIndex = 0 };
        var first = new DatePicker { Date = vm.Today.AddMonths(-6).ToDateTime(TimeOnly.MinValue), Format = "dd.MM.yyyy" };
        var last = new DatePicker { Date = vm.Today.ToDateTime(TimeOnly.MinValue), Format = "dd.MM.yyyy" };
        var format = new Picker { ItemsSource = new[] { "CSV", "XLSX", "PDF" }, SelectedIndex = 0 };
        var result = new Label { Text = "Выберите отчёт и период." };
        var content = new VerticalStackLayout { Padding = 24, Spacing = 12 };
        content.Children.Add(new Label { Text = "Отчёты по парку", FontSize = 26, FontAttributes = FontAttributes.Bold });
        foreach (var (label, input) in new (string, View)[]
        {
            ("Вид отчёта", kind), ("Начало периода", first), ("Конец периода", last), ("Формат", format)
        })
        {
            content.Children.Add(new Label { Text = label });
            content.Children.Add(input);
        }
        content.Children.Add(new Label { Text = "Реестр, складские остатки и состояние парка отражают текущие данные." });
        content.Children.Add(MachinePassportPage.Action("Проверить выборку", async () =>
        {
            var (report, _, _) = await Prepare();
            result.Text = report.Rows.Length == 0 ? "За выбранный период записей нет." :
                $"Строк в отчёте: {report.Rows.Length}.";
        }));
        content.Children.Add(MachinePassportPage.Action("Экспортировать", async () =>
        {
            var (report, from, to) = await Prepare();
            string selected = format.SelectedItem as string ?? "CSV";
            string organization = Preferences.Default.Get("organization", "Учебное хозяйство AgroFleet");
            var path = Path.Combine(FileSystem.CacheDirectory,
                $"AgroFleet-{vm.Today:yyyyMMdd}-{kind.SelectedIndex+1:D2}.{selected.ToLowerInvariant()}");
            await Task.Run(() =>
            {
                if (selected == "PDF")
                {
                    PdfReport.Save(path, report, organization, from, to, vm.Today);
                    return;
                }
                using var stream = File.Create(path);
                if (selected == "XLSX")
                    Reports.WriteXlsx(stream, report, organization, from, to, vm.Today);
                else
                {
                    using var writer = new StreamWriter(stream, new UTF8Encoding(true));
                    Reports.WriteCsv(writer, report);
                }
            });
            result.Text = $"Сформирован отчёт. Строк: {report.Rows.Length}.";
            string media = selected switch
            {
                "XLSX" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "PDF" => "application/pdf",
                _ => "text/csv"
            };
            await Share.Default.RequestAsync(new ShareFileRequest(report.Name, new ShareFile(path, media)));
        }));
        content.Children.Add(result);
        Content = new ScrollView { Content = content };

        async Task<(FleetReport Report, DateOnly From, DateOnly To)> Prepare()
        {
            if (first.Date is not DateTime start || last.Date is not DateTime end)
                throw new RuleViolation("Выберите обе даты.");
            var from = DateOnly.FromDateTime(start);
            var to = DateOnly.FromDateTime(end);
            await vm.Refresh();
            return (Reports.Build(vm.State, kind.SelectedIndex, from, to, vm.Today), from, to);
        }
    }
}
