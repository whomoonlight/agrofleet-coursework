using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class OperationsOverviewPage : ContentPage
{
    private readonly Workspace workspace;
    private readonly VerticalStackLayout rows = new() { Spacing=10 };
    private readonly DatePicker month = new() { Format="MMMM yyyy" };
    private readonly bool calendar;

    public OperationsOverviewPage(Workspace workspace,bool calendar)
    {
        this.workspace=workspace;
        this.calendar=calendar;
        Title=calendar ? "Календарь ТО" : "Уведомления";
        var body=new VerticalStackLayout { Padding=20, Spacing=12 };
        body.Children.Add(new Label { Text=Title, FontSize=25, FontAttributes=FontAttributes.Bold });
        body.Children.Add(new Label { Text=calendar
            ? "Выберите любую дату нужного месяца. Сроки и назначения показаны отдельно."
            : "Текущие сроки, открытые заявки и остатки ниже минимума." });
        if (calendar)
        {
            month.Date=workspace.Today.ToDateTime(TimeOnly.MinValue);
            month.DateSelected+=(_,_)=>Show();
            body.Children.Add(month);
        }
        body.Children.Add(rows);
        Content=new ScrollView { Content=body };
        Show();
    }

    private void Show()
    {
        rows.Children.Clear();
        var jobs=Analytics.WorkPlan(workspace.State,workspace.Today)
            .Where(x=>x.Work.Status is WorkStatus.Scheduled or WorkStatus.InProgress);
        if (calendar)
        {
            var selected=month.Date ?? DateTime.Today;
            var dates=jobs.SelectMany(job=>new[]
            {
                (Day:job.Work.Assigned,Text:$"{job.Machine}. {job.Work.Title}. Назначено"),
                (Day:job.Plan?.CalendarLimit,Text:$"{job.Machine}. {job.Work.Title}. Регламент")
            }).Where(x=>x.Day?.Month==selected.Month && x.Day?.Year==selected.Year)
              .OrderBy(x=>x.Day).GroupBy(x=>x.Day);
            foreach (var group in dates)
            {
                rows.Children.Add(new Label {Text=group.Key?.ToString("dd MMMM"),FontAttributes=FontAttributes.Bold,FontSize=18});
                foreach (var item in group) rows.Children.Add(new Label {Text=item.Text});
            }
        }
        else
        {
            foreach (var item in workspace.Inbox)
                Add(item.Title,$"{item.Time:g}. {item.Detail}");
            foreach (var job in jobs.Where(x=>x.Plan?.Urgency is Urgency.Due or Urgency.Overdue or Urgency.Approaching))
                Add(Workspace.WorkState(job),$"{job.Machine}. {job.Work.Title}");
            foreach (var repair in workspace.State.Repairs.Where(x=>x.Status!=RepairStatus.Closed))
                Add("Открытая неисправность",repair.Description);
            foreach (var part in workspace.State.Parts.Where(x=>workspace.State.Available(x)<=x.Minimum))
                Add("Низкий доступный остаток",$"{part.Name}: {workspace.State.Available(part)} {part.Unit}");
        }
        if (rows.Children.Count==0)
            rows.Children.Add(new Label {Text=calendar ? "На этот месяц нет активных дат." : "Сейчас нет активных предупреждений."});
    }

    private void Add(string heading,string description)
    {
        rows.Children.Add(new Label {Text=heading,FontAttributes=FontAttributes.Bold});
        rows.Children.Add(new Label {Text=description, Margin=new Thickness(0,0,0,8)});
    }
}
