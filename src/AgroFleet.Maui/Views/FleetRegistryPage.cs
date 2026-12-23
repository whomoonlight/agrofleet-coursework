using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class FleetRegistryPage : ContentPage
{
    private static readonly string[] columns =
    [
        "Номер", "Категория", "Марка", "Модель", "Год", "Серийный №", "Ввод в парк",
        "Моточасы", "Состояние", "Ответственный", "Последнее ТО", "Следующее ТО", "Действия"
    ];
    private static readonly double[] widths = [86, 126, 112, 122, 54, 118, 100, 92, 110, 150, 100, 125, 108];

    private readonly Workspace vm;
    private readonly SearchBar search = new() { Placeholder = "Номер, марка, модель или серийный номер" };
    private readonly Picker categories = new() { Title = "Категория", WidthRequest = 148 };
    private readonly Picker statuses = new() { ItemsSource = new[] { "Активная техника", "Исправна", "На ТО", "В ремонте", "Архив", "Все состояния" }, SelectedIndex = 0 };
    private readonly Picker order = new() { ItemsSource = new[] { "По номеру", "По модели", "По году", "По наработке" }, SelectedIndex = 0 };
    private readonly Label info = new();
    private readonly VerticalStackLayout rows = new() { Spacing = 1 };
    private bool ready;

    public FleetRegistryPage(Workspace vm)
    {
        this.vm = vm;
        Title = "Техника";
        var root = new Grid { Padding = new Thickness(22, 16), RowSpacing = 10 };
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        var filters = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center };
        search.WidthRequest = 245;
        filters.Children.Add(search);
        filters.Children.Add(categories);
        filters.Children.Add(statuses);
        filters.Children.Add(order);
        if (vm.CanManage) filters.Children.Add(MachinePassportPage.Action("Добавить технику", () => vm.Add("Техника")));
        root.Add(filters, 0, 0);
        root.Add(info, 0, 1);
        root.Add(new ScrollView { Orientation = ScrollOrientation.Both, Content = rows }, 0, 2);
        Content = root;
        search.TextChanged += (_, _) => Render();
        foreach (var filter in new[] { categories, statuses, order })
            filter.SelectedIndexChanged += (_, _) => Render();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Refresh();
    }

    public void Search(string query) => search.Text = query;
    public void ApplyStatus(string status)
    {
        if (statuses.ItemsSource.Contains(status)) statuses.SelectedItem = status;
    }

    private async Task Refresh()
    {
        try
        {
            await vm.Refresh();
            ready = false;
            var selected = categories.SelectedItem;
            categories.ItemsSource = new[] { "Все категории" }.Concat(vm.State.Machines.Select(x => x.Category)
                .Distinct().Order()).ToArray();
            categories.SelectedItem = categories.ItemsSource.Contains(selected) ? selected : categories.ItemsSource[0];
            ready = true;
            Render();
        }
        catch (Exception e) { info.Text = Workspace.Explain(e); }
    }

    private void Render()
    {
        if (!ready) return;
        var state = vm.State;
        string query = search.Text?.Trim() ?? "";
        var selected = state.Machines.Where(machine => Matches(machine));
        var sorted = order.SelectedIndex switch
        {
            1 => selected.OrderBy(x => x.Model),
            2 => selected.OrderByDescending(x => x.Year),
            3 => selected.OrderByDescending(state.Hours),
            _ => selected.OrderBy(x => x.Inventory)
        };
        var machineRows = sorted.ThenBy(x => x.Inventory).ToArray();
        var plans = Analytics.WorkPlan(state, vm.Today).Where(x => x.Work.Status is WorkStatus.Scheduled or WorkStatus.InProgress)
            .ToLookup(x => x.Work.MachineId);
        var last = state.Work.Where(x => x.Status == WorkStatus.Completed && x.Completed.HasValue)
            .ToLookup(x => x.MachineId);
        var people = state.Employees.ToDictionary(x => x.Id);
        rows.Children.Clear();
        info.Text = $"Машин: {machineRows.Length} из {state.Machines.Count}. Таблица прокручивается по горизонтали.";
        rows.Children.Add(Row(columns, header: true));
        foreach (var machine in machineRows)
        {
            string person = machine.EmployeeId is Guid id ? people.GetValueOrDefault(id)?.Name ?? "—" : "—";
            var plan = plans[machine.Id].OrderBy(x => x.Work.Assigned ?? x.Plan?.Forecast ?? x.Plan?.CalendarLimit ??
                DateOnly.MaxValue).FirstOrDefault();
            var nextDate = plan?.Work.Assigned ?? plan?.Plan?.Forecast ?? plan?.Plan?.CalendarLimit;
            string next = nextDate?.ToString("dd.MM.yyyy") ??
                (plan?.Plan?.HourLimit is decimal limit ? $"{limit:0.#} мч" : "—");
            string? lastDate = last[machine.Id].Max(x => x.Completed)?.ToString("dd.MM.yyyy");
            var row = Row([machine.Inventory, machine.Category, machine.Manufacturer, machine.Model, machine.Year.ToString(),
                machine.Serial, machine.Commissioned.ToString("dd.MM.yyyy"), $"{state.Hours(machine):0.##}",
                Workspace.MachineState(machine.Status), person, lastDate ?? "—", next], status: machine.Status);
            row.Add(MachinePassportPage.Action("Паспорт", () => vm.OpenPassport(machine.Id)), widths.Length - 1, 0);
            rows.Children.Add(row);
        }
        if (machineRows.Length == 0) rows.Children.Add(new Label { Text = "По заданным фильтрам техника не найдена.", Margin = 12 });

        bool Matches(Machine machine)
        {
            if (categories.SelectedIndex > 0 && !Equals(categories.SelectedItem, machine.Category)) return false;
            if (statuses.SelectedIndex == 0 && machine.Status == MachineStatus.Archived ||
                statuses.SelectedIndex is >= 1 and <= 4 && !Equals(statuses.SelectedItem, Workspace.MachineState(machine.Status))) return false;
            return query.Length == 0 || $"{machine.Inventory} {machine.Model} {machine.Manufacturer} {machine.Serial}"
                .Contains(query, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static Grid Row(string[] cells, bool header = false, MachineStatus? status = null)
    {
        var row = new Grid { ColumnSpacing = 1, MinimumHeightRequest = 43, Padding = new Thickness(4, 2) };
        row.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb(header ? "#DDE9E2" : "#FFFFFF"),
            Color.FromArgb(header ? "#294437" : "#172720"));
        foreach (var width in widths) row.ColumnDefinitions.Add(new ColumnDefinition(width));
        for (int i = 0; i < cells.Length; i++)
        {
            var label = new Label { Text = string.IsNullOrWhiteSpace(cells[i]) ? "—" : cells[i], FontSize = 13,
                Margin = new Thickness(6, 3), VerticalTextAlignment = TextAlignment.Center,
                FontAttributes = header || i is 0 or 8 ? FontAttributes.Bold : FontAttributes.None };
            if (i == 8 && status is MachineStatus.Repair)
                label.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#9E3029"), Color.FromArgb("#FFB0A8"));
            if (i == 8 && status is MachineStatus.Service)
                label.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#8A4B08"), Color.FromArgb("#FFD18A"));
            row.Add(label, i, 0);
        }
        return row;
    }
}
