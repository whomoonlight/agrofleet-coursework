using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.Services;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class MachinePassportPage : ContentPage
{
    private readonly Workspace vm;
    private readonly Guid id;

    public MachinePassportPage(Workspace vm, Machine machine)
    {
        this.vm = vm;
        id = machine.Id;
        Title = "Паспорт техники";
        Render(machine);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            await vm.Refresh();
            if (vm.State.Machines.Find(x => x.Id == id) is Machine machine) Render(machine);
        }
        catch (Exception e) { await DisplayAlertAsync("AgroFleet", Workspace.Explain(e), "Закрыть"); }
    }

    private void Render(Machine machine)
    {
        var state=vm.State;
        var body=new VerticalStackLayout { Padding=20, Spacing=10 };
        body.Children.Add(new Label { Text=$"{machine.Inventory} · {machine.Model}",FontSize=26,FontAttributes=FontAttributes.Bold });
        body.Children.Add(new Label { Text=$"{machine.Category} · {machine.Manufacturer} · {machine.Year} г." });
        body.Children.Add(new Label { Text=$"Серийный № {Value(machine.Serial)}\nРегистрационный № {Value(machine.Registration)}\n" +
            $"Ввод в эксплуатацию {machine.Commissioned:dd.MM.yyyy}\nМесто хранения {Value(machine.Location)}\n" +
            $"Ответственный {state.Employees.Find(x=>x.Id==machine.EmployeeId)?.Name ?? "—"}\n" +
            $"Наработка {state.Hours(machine):0.##} мч, пробег {state.Kilometers(machine):0.##} км" });
        body.Children.Add(new Label { Text=$"Состояние: {Workspace.MachineState(machine.Status)}",
            FontSize=16,FontAttributes=FontAttributes.Bold });
        if (machine.Status != MachineStatus.Archived)
        {
            var actions = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
            AddAction("Внести наработку", () => vm.RecordHours(id));
            AddAction("Создать ремонт", () => vm.ReportDefect(id));
            if (vm.CanManage)
            {
                AddAction("Запланировать ТО", () => vm.ManualWork(id));
                AddAction("Записать заправку", () => vm.RecordFuel(id));
                AddAction("Изменить или архивировать", () => vm.MachineActions(id));
            }
            body.Children.Add(actions);
            void AddAction(string title, Func<Task> command)
            {
                var button = Action(title, command);
                button.Margin = new Thickness(0, 0, 8, 8);
                actions.Children.Add(button);
            }
        }
        AddHeading(body,"Характеристики");
        body.Children.Add(new Label { Text=Value(machine.Specifications) });
        if (!string.IsNullOrWhiteSpace(machine.Notes)) body.Children.Add(new Label { Text=machine.Notes });

        var firstPhoto=state.Attachments.FirstOrDefault(x=>x.MachineId==id && x.WorkId is null && x.RepairId is null &&
            x.MimeType.StartsWith("image/",StringComparison.Ordinal));
        if (firstPhoto is not null)
        {
            var image=new Image { Source=ImageSource.FromStream(()=>new MemoryStream(firstPhoto.Content,false)),
                Aspect=Aspect.AspectFit,HeightRequest=180 };
            SemanticProperties.SetDescription(image,"Фото техники");
            body.Children.Add(image);
        }
        body.Children.Add(Action("Документы и фото",()=>vm.OpenAttachments(id)));
        body.Children.Add(Action("QR-код машины",()=>OpenQr(machine)));

        AddHistory("Эксплуатация", state.Usage.Where(x=>x.MachineId==id).OrderByDescending(x=>x.Start)
            .Select(x=>$"{x.Start:dd.MM.yyyy} · {x.Operation} · {x.EndHours-x.StartHours:0.##} мч"));
        AddHistory("Работы ТО",state.Work.Where(x=>x.MachineId==id).OrderByDescending(x=>x.Completed ?? x.Assigned)
            .Select(x=>$"{x.Title} · {(x.Completed is DateOnly day ? $"выполнено {day:dd.MM.yyyy}" : "в плане или истории")}"));
        AddHistory("Ремонты",state.Repairs.Where(x=>x.MachineId==id).OrderByDescending(x=>x.Opened)
            .Select(x=>$"{x.Opened:dd.MM.yyyy} · {x.Description}"));
        var workIds = state.Work.Where(x => x.MachineId == id).Select(x => x.Id).ToHashSet();
        var repairIds = state.Repairs.Where(x => x.MachineId == id).Select(x => x.Id).ToHashSet();
        AddHistory("Запчасти", state.Stock.Where(x => x.Delta < 0 && (x.WorkId is Guid work && workIds.Contains(work) ||
                x.RepairId is Guid repair && repairIds.Contains(repair))).OrderByDescending(x => x.Day)
            .Select(x => $"{x.Day:dd.MM.yyyy} · {state.Parts.Find(p => p.Id == x.PartId)?.Name} · {-x.Delta}"));
        AddHistory("Заправки", state.Expenses.Where(x => x.MachineId == id && x.FuelLiters > 0).OrderByDescending(x => x.Day)
            .Select(x => $"{x.Day:dd.MM.yyyy} · {x.FuelKind ?? x.Category} · {x.FuelLiters:0.##} л · {x.Amount / 100m:N2} ₽"));
        var shifts = state.Usage.Where(x => x.MachineId == id).ToArray();
        var consumption = FuelAccounting.ConsumptionPerHour(shifts.Sum(x => x.FuelLiters), shifts.Sum(x => x.EndHours - x.StartHours));
        body.Children.Add(new Label { Text = consumption is decimal rate
            ? $"Расход по сменам: {rate:0.##} л/мч" : "Расход на моточас появится после записи смен." });
        var costs=Analytics.CostEntries(state).Where(x=>x.Machine==id).Sum(x=>x.Kopecks);
        AddHeading(body,"Эксплуатационные затраты");
        body.Children.Add(new Label { Text=$"{costs/100m:N2} ₽ по доступной истории" });
        Content=new ScrollView { Content=body };

        void AddHistory(string label,IEnumerable<string> history)
        {
            AddHeading(body,label);
            var records=history.ToArray();
            foreach (var line in records.Take(5)) body.Children.Add(new Label { Text=line });
            if (records.Length==0) body.Children.Add(new Label { Text="Записей пока нет." });
            if (records.Length > 5)
                body.Children.Add(Action($"Вся история ({records.Length})", async () =>
                {
                    var entries = new VerticalStackLayout { Padding = 20, Spacing = 8 };
                    foreach (var line in records) entries.Children.Add(new Label { Text = line });
                    var page = new ContentPage { Title = label, Content = new ScrollView { Content = entries } };
                    Shell.SetNavBarIsVisible(page, true);
                    await Shell.Current.Navigation.PushAsync(page);
                }));
        }
    }

    private static string Value(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
    private static void AddHeading(Layout body,string text) => body.Children.Add(new Label
    { Text=text,FontSize=19,FontAttributes=FontAttributes.Bold,Margin=new Thickness(0,8,0,0) });

    internal static Button Action(string title,Func<Task> run)
    {
        var button = new Button { Text=title, HorizontalOptions=LayoutOptions.Start };
        button.Clicked+=async (_,_) =>
        {
            button.IsEnabled=false;
            try { await run(); }
            catch (Exception e) { await Shell.Current.DisplayAlertAsync("AgroFleet",Workspace.Explain(e),"Закрыть"); }
            finally { button.IsEnabled=true; }
        };
        return button;
    }

    private static async Task OpenQr(Machine machine)
    {
        byte[] png=await Task.Run(()=>EquipmentQr.Png(machine.Id));
        var page=new ContentPage { Title="QR-код машины" };
        var body=new VerticalStackLayout { Padding=20, Spacing=14 };
        body.Children.Add(new Label { Text=$"{machine.Inventory} · {machine.Model}", FontSize=23, FontAttributes=FontAttributes.Bold });
        body.Children.Add(new Image { Source=ImageSource.FromStream(()=>new MemoryStream(png,false)),
            WidthRequest=248, HeightRequest=248, HorizontalOptions=LayoutOptions.Start });
        body.Children.Add(new Label { Text=machine.Id.ToString() });
        body.Children.Add(Action("Поделиться PNG",async ()=>
        {
            string file=Path.Combine(FileSystem.CacheDirectory,$"AgroFleet-QR-{machine.Id:N}.png");
            await File.WriteAllBytesAsync(file,png);
            await Share.Default.RequestAsync(new ShareFileRequest("QR-код AgroFleet",new ShareFile(file,"image/png")));
        }));
        page.Content=new ScrollView { Content=body };
        Shell.SetNavBarIsVisible(page,true);
        await Shell.Current.Navigation.PushAsync(page);
    }
}
