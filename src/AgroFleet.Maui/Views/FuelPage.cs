using AgroFleet.Application;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class FuelPage : ContentPage
{
    private readonly Workspace vm;
    private readonly DatePicker first;
    private readonly DatePicker last;
    private readonly Picker machine = new() { Title = "Техника", ItemDisplayBinding = new Binding(nameof(Choice.Name)) };
    private readonly VerticalStackLayout ledger = new() { Spacing = 6 };
    private bool ready;

    public FuelPage(Workspace vm)
    {
        this.vm = vm;
        Title = "ГСМ";
        first = new DatePicker { Date = vm.Today.AddMonths(-3).ToDateTime(TimeOnly.MinValue), Format = "dd.MM.yyyy" };
        last = new DatePicker { Date = vm.Today.ToDateTime(TimeOnly.MinValue), Format = "dd.MM.yyyy" };
        var body = new VerticalStackLayout { Padding = 22, Spacing = 10 };
        body.Children.Add(new Label { Text = "Журнал заправок", FontSize = 25, FontAttributes = FontAttributes.Bold });
        body.Children.Add(machine);
        var dates = new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "С" }, first, new Label { Text = "По" }, last } };
        body.Children.Add(dates);
        if (vm.CanManage)
            body.Children.Add(MachinePassportPage.Action("Записать заправку", () =>
                vm.RecordFuel(machine.SelectedItem is Choice { Id: var id } && id != Guid.Empty ? id : null)));
        body.Children.Add(ledger);
        Content = new ScrollView { Content = body };
        machine.SelectedIndexChanged += (_, _) => Render();
        first.DateSelected += (_, _) => Render();
        last.DateSelected += (_, _) => Render();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            await vm.Refresh();
            ready = false;
            Guid? selected = (machine.SelectedItem as Choice)?.Id;
            var options = new[] { new Choice(Guid.Empty, "Все машины") }.Concat(vm.State.Machines.OrderBy(x => x.Inventory)
                .Select(x => new Choice(x.Id, $"{x.Inventory} · {x.Model}"))).ToArray();
            machine.ItemsSource = options;
            machine.SelectedItem = options.FirstOrDefault(x => x.Id == selected) ?? options[0];
            ready = true;
            Render();
        }
        catch (Exception e) { ledger.Children.Add(new Label { Text = Workspace.Explain(e) }); }
    }

    private void Render()
    {
        if (!ready) return;
        ledger.Children.Clear();
        if (first.Date is not DateTime start || last.Date is not DateTime end || start > end)
        {
            ledger.Children.Add(new Label { Text = "Проверьте даты периода." });
            return;
        }
        var from = DateOnly.FromDateTime(start);
        var to = DateOnly.FromDateTime(end);
        Guid selected = (machine.SelectedItem as Choice)?.Id ?? Guid.Empty;
        bool Includes(Guid id, DateOnly day) => (selected == Guid.Empty || selected == id) && day >= from && day <= to;
        var entries = vm.State.Expenses.Where(x => x.FuelLiters > 0 && Includes(x.MachineId, x.Day))
            .OrderByDescending(x => x.Day).ToArray();
        var shifts = vm.State.Usage.Where(x => Includes(x.MachineId, DateOnly.FromDateTime(x.End))).ToArray();
        var rate = FuelAccounting.ConsumptionPerHour(shifts.Sum(x => x.FuelLiters), shifts.Sum(x => x.EndHours - x.StartHours));
        var machines = vm.State.Machines.ToDictionary(x => x.Id);
        var staff = vm.State.Employees.ToDictionary(x => x.Id);
        ledger.Children.Add(new Label { Text = $"Заправлено {entries.Sum(x => x.FuelLiters):N1} л · {entries.Sum(x => x.Amount)/100m:N2} ₽",
            FontSize = 18, FontAttributes = FontAttributes.Bold });
        ledger.Children.Add(new Label { Text = rate is decimal consumption ? $"Расход по сменам: {consumption:N2} л/мч" :
            "Расход в л/мч доступен при записанной наработке." });
        if (entries.Length == 0) ledger.Children.Add(new Label { Text = "Заправок за выбранный период нет." });
        foreach (var e in entries)
        {
            string person = e.EmployeeId is Guid id ? staff.GetValueOrDefault(id)?.Name ?? "—" : "—";
            ledger.Children.Add(new Label { Text = $"{e.Day:dd.MM.yyyy} · {machines.GetValueOrDefault(e.MachineId)?.Inventory} · {e.FuelKind ?? e.Category}",
                FontAttributes = FontAttributes.Bold });
            ledger.Children.Add(new Label { Text = $"{e.FuelLiters:N1} л · {e.Amount / 100m:N2} ₽ · {person}" });
        }
    }
}
