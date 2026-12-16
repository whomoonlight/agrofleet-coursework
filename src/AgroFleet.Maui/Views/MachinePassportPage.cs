using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.Services;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class MachinePassportPage : ContentPage
{
    public MachinePassportPage(Workspace vm, Machine machine)
    {
        Title="Паспорт техники";
        var id=machine.Id;
        var state=vm.State;
        var body=new VerticalStackLayout { Padding=20, Spacing=10 };
        body.Children.Add(new Label { Text=$"{machine.Inventory} · {machine.Model}",FontSize=26,FontAttributes=FontAttributes.Bold });
        body.Children.Add(new Label { Text=$"{machine.Category} · {machine.Manufacturer} · {machine.Year} г." });
        body.Children.Add(new Label { Text=$"Серийный № {Value(machine.Serial)}\nРегистрационный № {Value(machine.Registration)}\n" +
            $"Ввод в эксплуатацию {machine.Commissioned:dd.MM.yyyy}\nМесто хранения {Value(machine.Location)}\n" +
            $"Ответственный {state.Employees.Find(x=>x.Id==machine.EmployeeId)?.Name ?? "—"}\n" +
            $"Наработка {state.Hours(machine):0.##} мч, пробег {state.Kilometers(machine):0.##} км" });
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
        var costs=Analytics.CostEntries(state).Where(x=>x.Machine==id).Sum(x=>x.Kopecks);
        AddHeading(body,"Эксплуатационные затраты");
        body.Children.Add(new Label { Text=$"{costs/100m:N2} ₽ по доступной истории" });
        Content=new ScrollView { Content=body };

        void AddHistory(string label,IEnumerable<string> history)
        {
            AddHeading(body,label);
            var records=history.Take(4).ToArray();
            foreach (var line in records) body.Children.Add(new Label { Text=line });
            if (records.Length==0) body.Children.Add(new Label { Text="Записей пока нет." });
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
