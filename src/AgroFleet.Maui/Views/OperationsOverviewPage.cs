using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class OperationsOverviewPage : ContentPage
{
    private readonly Workspace workspace;
    private readonly VerticalStackLayout rows = new() { Spacing=10 };
    private readonly DatePicker date = new() { Format="dd MMMM yyyy" };
    private readonly Picker mode = new() { ItemsSource=new[] {"Месяц","Неделя","Ближайшие"} };
    private readonly Picker equipment = new() { Title="Техника" };
    private readonly Picker worker = new() { Title="Исполнитель" };
    private readonly Picker department = new() { Title="Подразделение" };
    private readonly bool calendar;

    public OperationsOverviewPage(Workspace workspace,bool calendar)
    {
        this.workspace=workspace;
        this.calendar=calendar;
        Title=calendar ? "Календарь ТО" : "Уведомления";
        var body=new VerticalStackLayout { Padding=20, Spacing=12 };
        body.Children.Add(new Label { Text=Title, FontSize=25, FontAttributes=FontAttributes.Bold });
        body.Children.Add(new Label { Text=calendar
            ? "Выберите период. Назначения, прогноз и регламентные даты подписаны отдельно."
            : "Текущие сроки, открытые заявки и остатки ниже минимума." });
        if (calendar)
        {
            Fill(equipment,"Вся техника",workspace.State.Machines.Select(x=>new Choice(x.Id,x.Inventory)));
            Fill(worker,"Все исполнители",workspace.State.Employees.Select(x=>new Choice(x.Id,x.Name)));
            Fill(department,"Все подразделения",workspace.State.Departments.Select(x=>new Choice(x.Id,x.Name)));
            mode.SelectedIndex=0;
            date.Date=workspace.Today.ToDateTime(TimeOnly.MinValue);
            foreach (var picker in new[] {mode,equipment,worker,department})
            {
                picker.SelectedIndexChanged+=(_,_)=>Show();
                body.Children.Add(picker);
            }
            date.DateSelected+=(_,_)=>Show();
            body.Children.Add(date);
            if (workspace.CanManage)
                body.Children.Add(MachinePassportPage.Action("Добавить работу ТО",() => workspace.ManualWork()));
        }
        body.Children.Add(rows);
        Content=new ScrollView { Content=body };
        Show();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try { await workspace.Refresh(); Show(); }
        catch (Exception e) { rows.Children.Add(new Label {Text=Workspace.Explain(e)}); }
    }

    private static void Fill(Picker picker,string all,IEnumerable<Choice> values)
    {
        picker.ItemsSource=new Choice[] {new(Guid.Empty,all)}.Concat(values.OrderBy(v=>v.Name)).ToList();
        picker.ItemDisplayBinding=new Binding(nameof(Choice.Name));
        picker.SelectedIndex=0;
    }

    private static bool Includes(Picker picker,Guid? value) =>
        picker.SelectedItem is not Choice choice || choice.Id==Guid.Empty || choice.Id==value;

    private void Show()
    {
        rows.Children.Clear();
        var jobs=Analytics.WorkPlan(workspace.State,workspace.Today)
            .Where(x=>x.Work.Status is WorkStatus.Scheduled or WorkStatus.InProgress);
        if (calendar)
        {
            var selected=DateOnly.FromDateTime(date.Date ?? DateTime.Today);
            var monday=selected.AddDays(-((int)selected.DayOfWeek+6)%7);
            var from=mode.SelectedIndex switch
            {
                1=>monday, 2=>workspace.Today, _=>new DateOnly(selected.Year,selected.Month,1)
            };
            var until=mode.SelectedIndex switch {1=>from.AddDays(7),2=>from.AddDays(30),_=>from.AddMonths(1)};
            var dates=jobs.Where(job=>Includes(equipment,job.Work.MachineId) && Includes(worker,job.Work.EmployeeId) &&
                Includes(department,workspace.State.Machines.Find(m=>m.Id==job.Work.MachineId)?.DepartmentId))
                .SelectMany(job=>new[]
                {
                    (Day:job.Work.Assigned,Text:Assigned(job),Job:job),
                    (Day:job.Plan?.CalendarLimit,Text:"Регламент",Job:job),
                    (Day:mode.SelectedIndex==2 && job.Work.Assigned is null &&
                        job.Plan?.CalendarLimit!=job.Plan?.Forecast ? job.Plan?.Forecast : null,Text:"Прогноз",Job:job)
                }).Where(x=>x.Day>=from && x.Day<until)
                .OrderBy(x=>x.Day).ThenBy(x=>x.Job.Work.StartMinute).GroupBy(x=>x.Day);
            foreach (var group in dates)
            {
                rows.Children.Add(new Label {Text=group.Key?.ToString("dd MMMM"),FontAttributes=FontAttributes.Bold,FontSize=18});
                foreach (var item in group)
                {
                    var state=new Label {Text=$"{item.Job.Machine} · {item.Text} · {Workspace.WorkState(item.Job)}"};
                    if (item.Job.Plan?.Urgency is Urgency.Due or Urgency.Overdue)
                        state.SetAppThemeColor(Label.TextColorProperty,Color.FromArgb("#9B2721"),Color.FromArgb("#FFA8A3"));
                    rows.Children.Add(state);
                    rows.Children.Add(MachinePassportPage.Action(item.Job.Work.Title,()=>workspace.OpenWork(item.Job.Work.Id)));
                }
            }
        }
        else
        {
            foreach (var item in workspace.Inbox) Add(item.Title,$"{item.Time:g}. {item.Detail}");
            foreach (var job in jobs.Where(x=>x.Plan?.Urgency is Urgency.Due or Urgency.Overdue or Urgency.Approaching))
                Add(Workspace.WorkState(job),$"{job.Machine}. {job.Work.Title}");
            foreach (var repair in workspace.State.Repairs.Where(x=>x.Active))
                Add("Открытая неисправность",repair.Description);
            foreach (var part in workspace.State.Parts.Where(x=>workspace.State.Available(x)<=x.Minimum))
                Add("Низкий доступный остаток",$"{part.Name}: {workspace.State.Available(part)} {part.Unit}");
        }
        if (rows.Children.Count==0)
            rows.Children.Add(new Label {Text=calendar ? "В выбранном периоде записей нет." : "Сейчас нет активных предупреждений."});
    }

    private static string Assigned(PlannedWork job) => job.Work.StartMinute is int minute ?
        $"Назначено {TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minute)):HH:mm}" : "Назначено";

    private void Add(string heading,string description)
    {
        rows.Children.Add(new Label {Text=heading,FontAttributes=FontAttributes.Bold});
        rows.Children.Add(new Label {Text=description, Margin=new Thickness(0,0,0,8)});
    }
}
