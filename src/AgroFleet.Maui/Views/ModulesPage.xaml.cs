using System.Text.Json;
using AgroFleet.Maui.ViewModels;
using AgroFleet.Maui.Services;
using AgroFleet.Application;
using CommunityToolkit.Mvvm.Input;

namespace AgroFleet.Maui.Views;

public partial class ModulesPage : ContentPage
{
    private readonly Workspace vm;
    public ModulesPage(Workspace vm)
    {
        InitializeComponent();
        this.vm = vm;
    }
    protected override void OnAppearing()
    {
        base.OnAppearing();
        Card Section(string name,string hint,Func<Task> open) => new(name,hint,"","Открыть",new AsyncRelayCommand(async () =>
        {
            try { await open(); }
            catch (Exception e) { await Shell.Current.DisplayAlertAsync("AgroFleet",Workspace.Explain(e),"Закрыть"); }
        }));
        var cards = new List<Card>();
        foreach (var (name,hint) in new (string,string)[]
        {
            ("Эксплуатация","Смены, моточасы, обработанная площадь"), ("Регламенты","Интервалы и правила технического обслуживания"),
            ("Ремонт","Неисправности и история ремонта"), ("Склад","Запчасти, инвентаризация и резервы"),
            ("Складские операции","Приход, списание, корректировка и цена"),
            ("Сотрудники","Ответственные за технику и работы"), ("Подразделения","Структура предприятия"),
            ("Поставщики","Справочник поставщиков"), ("Расходы","Заправки и эксплуатационные расходы"),
            ("История операций","Журнал изменений")
        })
            cards.Add(Section(name,hint,() =>
            {
                var page = new RecordsPage(vm,name);
                Shell.SetNavBarIsVisible(page,true);
                return Shell.Current.Navigation.PushAsync(page);
            }));
        cards.Add(Section("QR и поиск машины","Сканировать QR, загрузить изображение или найти по номеру",vm.LocateMachine));
        cards.Add(Section("Календарь ТО","Назначения и регламентные даты по месяцам", () => OpenOverview(true)));
        cards.Add(Section("Уведомления","Сроки, неисправности и минимальные остатки", () => OpenOverview(false)));
        cards.Add(Section("Аналитика","Расходы по месяцам", async () =>
        {
            await vm.Refresh();
            var page = new AnalyticsPage(vm);
            Shell.SetNavBarIsVisible(page,true);
            await Shell.Current.Navigation.PushAsync(page);
        }));
        cards.Add(Section("Отчёты", "Таблицы по парку, работам и складу в XLSX и PDF", ExportReport));
        if (vm.CanManage) cards.Add(Section("Импорт техники", "Проверка, просмотр и загрузка CSV", Import));
        cards.Add(Section("Резервная копия", "Сохранение и восстановление учебной базы", Backup));
        cards.Add(Section("Организация", "Название в заголовке отчётов", Organization));
        cards.Add(Section("Настройки","Тема, напоминания и информация о подключении",async ()=>
        {
            await vm.Refresh();
            var page=new SettingsPage(vm);
            Shell.SetNavBarIsVisible(page,true);
            await Shell.Current.Navigation.PushAsync(page);
        }));
        cards.Add(Section("Подключение","Сервер и учётная запись",vm.Connect));
        cards.Add(Section("Синхронизация","Отправить очередь и получить текущие данные",() => vm.Synchronize()));
        cards.Add(Section("Принять серверную версию","Разрешение конфликта локальной копии",() => vm.Synchronize(true)));
        cards.Add(Section("Учебный режим","Открыть отдельную локальную базу",vm.Demo));
        Menu.ItemsSource = cards;
    }
    private async Task OpenOverview(bool calendar)
    {
        await vm.Refresh();
        var page = new OperationsOverviewPage(vm,calendar);
        Shell.SetNavBarIsVisible(page,true);
        await Shell.Current.Navigation.PushAsync(page);
    }

    private async Task Organization()
    {
        var title = await Shell.Current.DisplayPromptAsync("Организация","Название для отчёта","Сохранить","Отмена",
            maxLength:100,initialValue:Preferences.Default.Get("organization", "Учебное хозяйство AgroFleet"));
        if (!string.IsNullOrWhiteSpace(title)) Preferences.Default.Set("organization",title.Trim());
    }

    private async Task Import()
    {
        var shell = Shell.Current;
        var mode = await shell.DisplayActionSheetAsync("Импорт CSV","Отмена",null,"Выбрать файл","Поделиться шаблоном CSV");
        if (mode == "Поделиться шаблоном CSV")
        {
            var template = Path.Combine(FileSystem.CacheDirectory,"AgroFleet-template.csv");
            await File.WriteAllTextAsync(template,PortableData.CsvTemplate);
            await Share.Default.RequestAsync(new ShareFileRequest("Шаблон AgroFleet",new ShareFile(template,"text/csv")));
            return;
        }
        if (mode != "Выбрать файл") return;
        var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Выберите CSV в UTF-8" });
        if (file is null) return;
        await using var stream = await file.OpenReadAsync();
        string text = await PortableData.ReadText(stream,256*1024);
        await vm.Refresh();
        var header=PortableData.CsvHeader(text);
        if (PortableData.MachineColumns.All(key=>header.Contains(key,StringComparer.OrdinalIgnoreCase)))
            await ConfirmImport(text);
        else
            await vm.MapImport(header,map=>ConfirmImport(text,map));
    }

    private async Task ConfirmImport(string csv,IReadOnlyDictionary<string,string>? mapping=null)
    {
        var shell=Shell.Current;
        var result=PortableData.ReadMachines(csv,vm.State,vm.Today,mapping);
        if (result.Errors.Count>0)
        {
            if (await shell.DisplayAlertAsync("Ошибки импорта",string.Join("\n",result.Errors.Take(12)),
                "Поделиться отчётом","Закрыть"))
            {
                string file=Path.Combine(FileSystem.CacheDirectory,"AgroFleet-import-errors.txt");
                await File.WriteAllLinesAsync(file,result.Errors);
                await Share.Default.RequestAsync(new ShareFileRequest("Ошибки импорта",new ShareFile(file,"text/plain")));
            }
            return;
        }
        if (result.Machines.Count==0)
        {
            await shell.DisplayAlertAsync("Импорт","Файл не содержит машин.","Закрыть");
            return;
        }
        var preview=string.Join("\n",result.Machines.Take(8).Select(x=>$"{x.Inventory}  {x.Model}, {x.Year}"));
        if (!await shell.DisplayAlertAsync("Подтвердите импорт",$"К добавлению {result.Machines.Count}\n\n"+preview,"Импортировать","Отмена")) return;
        await vm.ImportMachines(result.Machines);
        await shell.DisplayAlertAsync("Импорт",$"Добавлено машин: {result.Machines.Count}","Готово");
    }

    private async Task Backup()
    {
        var shell = Shell.Current;
        await vm.Refresh();
        if (!vm.IsDemo) throw new AgroFleet.Domain.RuleViolation("Копирование доступно в учебном режиме.");
        var stamp = Preferences.Default.Get("agro.backup-date","ещё не создавалась");
        var mode = await shell.DisplayActionSheetAsync($"Последняя локальная копия: {stamp}","Отмена",null,"Создать копию","Восстановить из файла");
        if (mode == "Создать копию")
        {
            var path = Path.Combine(FileSystem.CacheDirectory,$"AgroFleet-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            await File.WriteAllTextAsync(path,JsonSerializer.Serialize(PortableData.MakeBackup(vm.State)));
            Preferences.Default.Set("agro.backup-date",DateTimeOffset.Now.ToString("g"));
            vm.AddNotice("Резервная копия","Создана копия учебной базы и её вложений.");
            await Share.Default.RequestAsync(new ShareFileRequest("Резервная копия AgroFleet",new ShareFile(path,"application/json")));
        }
        else if (mode == "Восстановить из файла")
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle="Выберите резервную копию AgroFleet" });
            if (file is null) return;
            await using var stream = await file.OpenReadAsync();
            var backup = JsonSerializer.Deserialize<BackupEnvelope>(await PortableData.ReadText(stream,PortableData.Limit * 4/3 + 1024))
                ?? throw new AgroFleet.Domain.RuleViolation("Некорректный файл копии.");
            var snapshot = PortableData.OpenBackup(backup);
            if (!await shell.DisplayAlertAsync("Восстановить базу?", $"Дата копии {backup.Created:g}, машин {snapshot.Machines.Count}. " +
                "Текущая учебная база будет заменена. Перед заменой создаётся локальная копия.","Восстановить","Отмена")) return;
            await vm.RestoreDemo(snapshot);
            await shell.DisplayAlertAsync("Резервная копия","Учебная база восстановлена.","Готово");
        }
    }

    private async Task ExportReport()
    {
        var shell = Shell.Current;
        var name = await shell.DisplayActionSheetAsync("Вид отчёта","Отмена",null,Reports.Names);
        int kind = Array.IndexOf(Reports.Names,name);
        if (kind < 0) return;
        var last = vm.Today;
        var first = last.AddMonths(-6);
        var period = await shell.DisplayPromptAsync("Начало периода","Формат ГГГГ-ММ-ДД","Продолжить","Отмена",
            initialValue:first.ToString("yyyy-MM-dd"));
        if (period is null) return;
        if (!DateOnly.TryParseExact(period,"yyyy-MM-dd",out first))
            throw new AgroFleet.Domain.RuleViolation("Введите дату в формате ГГГГ-ММ-ДД.");
        var end = await shell.DisplayPromptAsync("Конец периода","Формат ГГГГ-ММ-ДД","Сформировать","Отмена",
            initialValue:last.ToString("yyyy-MM-dd"));
        if (end is null) return;
        if (!DateOnly.TryParseExact(end,"yyyy-MM-dd",out last))
            throw new AgroFleet.Domain.RuleViolation("Введите дату в формате ГГГГ-ММ-ДД.");
        await vm.Refresh();
        var report = Reports.Build(vm.State,kind,first,last,vm.Today);
        var format = await shell.DisplayActionSheetAsync("Формат отчёта","Отмена",null,"XLSX","PDF");
        if (format is not ("XLSX" or "PDF")) return;
        var folder = FileSystem.CacheDirectory;
        string organization = Preferences.Default.Get("organization", "Учебное хозяйство AgroFleet");
        var path = Path.Combine(folder,$"AgroFleet-{vm.Today:yyyyMMdd}-{kind+1:D2}.{format.ToLowerInvariant()}");
        await Task.Run(() =>
        {
            if (format == "PDF")
                PdfReport.Save(path,report,organization,first,last,vm.Today);
            else
            {
                using var stream = File.Create(path);
                Reports.WriteXlsx(stream,report,organization,first,last,vm.Today);
            }
        });
        var contentType = format == "PDF" ? "application/pdf" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        await Share.Default.RequestAsync(new ShareFileRequest(name!,new ShareFile(path,contentType)));
    }
}
