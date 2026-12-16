using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.Services;
using AgroFleet.Maui.Views;
using CommunityToolkit.Mvvm.Input;

namespace AgroFleet.Maui.ViewModels;

public sealed class Workspace(FleetClient client)
{
    public Fleet State { get; private set; } = new();
    public bool IsDemo => !client.OnlineMode;
    public DateOnly Today => client.Today;
    public async Task Refresh() => State = await client.Load();
    public string ConnectionStatus => client.ConnectionStatus;
    public IReadOnlyList<InboxEvent> Inbox => NotificationInbox.Read(client.Scope);
    public void AddNotice(string title,string detail) => NotificationInbox.Record(client.Scope,title,detail);

    private async Task Commit<T>(string kind,T model)
    {
        await client.Save(kind,model);
        await Refresh();
        if (kind=="repair.save" && model is Repair r)
            AddNotice("Заявка на ремонт",r.Description);
    }

    public Task SaveAttachment(Attachment file) => Commit("attachment.add",file);
    public Task RemoveAttachment(Guid id) => Commit("attachment.remove",id);

    public async Task OpenPassport(Guid id)
    {
        await Refresh();
        var machine=State.Machines.Find(m=>m.Id==id)
            ?? throw new RuleViolation("Машина отсутствует в доступном парке.");
        await OpenPage(new MachinePassportPage(this,machine));
    }

    private static Task OpenPage(ContentPage page)
    {
        Shell.SetNavBarIsVisible(page,true);
        return ShellView.Navigation.PushAsync(page);
    }

    public Task OpenAttachments(Guid machine,Guid? work=null,Guid? repair=null) =>
        OpenPage(new AttachmentPage(this,machine,work,repair,
            client.CanManage || work is not null && client.Role=="Mechanic" ||
            repair is not null && client.Role is "Mechanic" or "Operator",client.CanManage));

    public async Task LocateMachine()
    {
        const string typed="Инвентарный номер или UUID", image="Импорт изображения QR", capture="Сканировать камерой";
        var method=await Menu("Найти машину",DeviceInfo.Platform==DevicePlatform.Android ? [capture,image,typed] : [image,typed]);
        if (method==typed)
        {
            string? query=await ShellView.DisplayPromptAsync("Поиск по идентификатору","Инвентарный номер или UUID","Найти","Отмена");
            if (string.IsNullOrWhiteSpace(query)) return;
            await Refresh();
            await OpenPassport(MachineLocator.ResolveTyped(State,query).Id);
        }
        else if (method is image or capture)
        {
            var photo=method==capture ? await EquipmentQr.Capture() :
                await FilePicker.Default.PickAsync(new PickOptions { PickerTitle="Выберите изображение с QR AgroFleet" });
            if (photo is null) return;
            string payload=await EquipmentQr.Decode(photo);
            await Refresh();
            await OpenPassport(MachineLocator.ResolveQr(State,payload).Id);
        }
    }

    public Task RestoreDemo(Fleet data) => client.RestoreDemo(data);
    public Task ImportMachines(List<Machine> rows) =>
        Commit("batch",new Batch(rows.Select(m=>FleetOperations.New(State,"machine.save",m,Today)).ToList()));

    public static string Explain(Exception e) => e switch
    {
        RuleViolation => e.Message,
        ConflictException => "Данные изменились. Обновите список и повторите действие.",
        HttpRequestException or TaskCanceledException => "Связь с сервером недоступна.",
        OverflowException => "Число выходит за допустимые пределы.",
        _ => "Операция не выполнена. Проверьте доступ к локальным данным."
    };

    private static Shell ShellView => Shell.Current;
    private static async Task<string?> Menu(string title, params string[] choices) =>
        await ShellView.DisplayActionSheetAsync(title,"Отмена",null,choices);
    private static async Task ShowForm(string title, Field[] fields, Func<Task> store)
    {
        async Task Close() => await ShellView.Navigation.PopModalAsync();
        var page = new EditorPage(new Form(title,fields,store,Close));
        await ShellView.Navigation.PushModalAsync(page);
    }
    private Card Card(string title, string detail, string status = "", Func<Task>? action = null) =>
        new(title, detail, status, action is null ? null : "Открыть",
            action is null ? null : new AsyncRelayCommand(async () =>
            {
                try { await Refresh(); await action(); }
                catch (Exception e) { await ShellView.DisplayAlertAsync("AgroFleet",Explain(e),"Закрыть"); }
            }));
    private IEnumerable<Choice> Machines => State.Machines.Where(x => x.Status != MachineStatus.Archived)
        .OrderBy(x => x.Inventory).Select(x => new Choice(x.Id,$"{x.Inventory} · {x.Model}"));
    private IEnumerable<Choice> People => State.Employees.OrderBy(x => x.Name).Select(x => new Choice(x.Id,x.Name));
    private IEnumerable<Choice> Departments => State.Departments.Select(x => new Choice(x.Id,x.Name));
    private IEnumerable<Choice> Parts => State.Parts.OrderBy(x => x.Code).Select(x => new Choice(x.Id,$"{x.Code} · {x.Name}"));
    private string MachineName(Guid id) => State.Machines.FirstOrDefault(x => x.Id == id)?.Inventory ?? "—";
    private string Person(Guid? id) => State.Employees.FirstOrDefault(x => x.Id == id)?.Name ?? "Не назначен";
    private static string Rub(long n) => $"{n / 100m:N2} ₽";
    private static string Date(DateOnly? d) => d?.ToString("dd.MM.yyyy") ?? "—";
    private static string MachineState(MachineStatus state) => state switch
    {
        MachineStatus.Ready => "Исправна", MachineStatus.Service => "На ТО", MachineStatus.Repair => "В ремонте", _ => "Архив"
    };
    public static string WorkState(PlannedWork w) => w.Work.Status switch
    {
        WorkStatus.Completed => "Выполнено", WorkStatus.Cancelled => "Отменено", WorkStatus.InProgress => "В работе",
        _ => w.Plan?.Urgency switch
        { Urgency.Overdue => "Просрочено", Urgency.Due => "Срок наступил", Urgency.Approaching => "Срок близко", _ => "Запланировано" }
    };

    public List<Card> BuildCards(string screen,string filter)
    {
        return screen switch
        {
            "Техника" => State.Machines.Where(m => filter == "Все" ? m.Status != MachineStatus.Archived : MachineState(m.Status) == filter)
                .OrderBy(m => m.Inventory).Select(m => Card($"{m.Inventory} · {m.Model}",
                    $"{m.Category} · {m.Manufacturer} · {m.Year} г.\nНаработка {State.Hours(m):0.##} мч · {Person(m.EmployeeId)}",
                    MachineState(m.Status), () => MachineActions(m.Id))).ToList(),
            "План ТО" => Analytics.WorkPlan(State,Today).Where(w => filter switch
                {
                    "Открытые" => w.Work.Status is WorkStatus.Scheduled or WorkStatus.InProgress,
                    "Выполненные" => w.Work.Status == WorkStatus.Completed,
                    "Просроченные" => w.Plan?.Urgency is Urgency.Overdue or Urgency.Due && w.Work.Status is WorkStatus.Scheduled or WorkStatus.InProgress,
                    _ => true
                }).Select(w => Card(w.Work.Title,
                $"{w.Machine}\nНазначено {Date(w.Work.Assigned)} · прогноз {Date(w.Plan?.Forecast)}\nРегламент {Date(w.Plan?.CalendarLimit)} · предел {w.Plan?.HourLimit?.ToString("0.##") ?? "—"} мч",
                WorkState(w),() => WorkActions(w.Work.Id))).ToList(),
            "Эксплуатация" => State.Usage.OrderByDescending(x => x.Start).Select(x =>
                Card($"{MachineName(x.MachineId)} · {x.Start:dd.MM.yyyy}",$"{x.StartHours:0.##} → {x.EndHours:0.##} мч · топливо {x.FuelLiters:0.##} л\n{Person(x.EmployeeId)} · {x.Operation}",
                "",()=>EditUsage(x.MachineId,x))).ToList(),
            "Регламенты" => State.Rules.Select(x => Card(x.Name,$"{x.Category} {x.Model}\n{x.Hours} мч · {x.Kilometers} км · {x.Days} дн.\n{x.Source}",
                Rub(x.PlannedCost), client.CanManage ? () => EditRule(x) : null)).ToList(),
            "Ремонт" => State.Repairs.OrderByDescending(x => x.Opened).Select(x => Card($"{MachineName(x.MachineId)} · {x.Description}",
                $"{Date(x.Opened)} · {Person(x.EmployeeId)}",x.Status switch {RepairStatus.Open=>"Открыта",RepairStatus.InProgress=>"В работе",_=>"Закрыта"},
                ()=>RepairActions(x.Id))).ToList(),
            "Склад" => State.Parts.OrderBy(x => x.Code).Select(x => Card($"{x.Code} · {x.Name}",
                $"На складе {State.Balance(x)} {x.Unit} · доступно {State.Available(x)} · минимум {x.Minimum}",
                State.Available(x)<=x.Minimum ? "Низкий остаток" : "", () => PartActions(x.Id))).ToList(),
            "Сотрудники" => State.Employees.Select(x => Card(x.Name,
                $"{x.Position} · {State.Departments.Find(d=>d.Id==x.DepartmentId)?.Name} · {x.Phone}","",
                client.CanManage ? ()=>EditEmployee(x) : null)).ToList(),
            "Подразделения" => State.Departments.Select(x => Card(x.Name,$"Сотрудников: {State.Employees.Count(e=>e.DepartmentId==x.Id)}","",
                client.CanManage ? ()=>EditDepartment(x) : null)).ToList(),
            "Поставщики" => State.Suppliers.Select(x => Card(x.Name,x.Contact,"",client.CanManage ? ()=>EditSupplier(x) : null)).ToList(),
            "Расходы" => State.Expenses.OrderByDescending(x=>x.Day).Select(x=>Card($"{x.Category} · {MachineName(x.MachineId)}",
                $"{Date(x.Day)} · топливо {x.FuelLiters:0.##} л",Rub(x.Amount))).ToList(),
            "История операций" => State.Audit.OrderByDescending(x=>x.Time).Select(x=>Card(x.Command,$"{x.Time:dd.MM.yyyy} · {x.Actor}")).ToList(),
            _ => []
        };
    }

    public bool CanAdd(string screen) => screen != "История операций" &&
        (client.CanManage || screen is "Эксплуатация" or "Ремонт");
    public Task Add(string title) => title switch
    {
        "Техника" => EditMachine(null),
        "План ТО" => ManualWork(),
        "Эксплуатация" => EditUsage(null),
        "Регламенты" => EditRule(null),
        "Ремонт" => EditRepair(null),
        "Склад" => EditPart(null),
        "Сотрудники" => EditEmployee(null),
        "Подразделения" => EditDepartment(null),
        "Поставщики" => EditSupplier(null),
        "Расходы" => EnterExpense(),
        _ => Task.CompletedTask
    };

    private async Task MachineActions(Guid id)
    {
        var m = State.Machines.First(x => x.Id == id);
        var choices = m.Status == MachineStatus.Archived ? new[] { "Паспорт" } : client.CanManage
            ? ["Паспорт","Внести наработку","Неисправность","Редактировать","В архив"] : ["Паспорт","Внести наработку","Неисправность"];
        switch (await Menu($"{m.Inventory} · {m.Model}", choices))
        {
            case "Паспорт":
                await OpenPassport(id);
                break;
            case "Внести наработку": await EditUsage(id); break;
            case "Неисправность": await EditRepair(id); break;
            case "Редактировать": await EditMachine(m); break;
            case "В архив":
                if (await ShellView.DisplayAlertAsync("Архив", "Снять машину с активного учёта?", "В архив", "Отмена"))
                    await Commit("machine.archive",id);
                break;
        }
    }

    private Task EditMachine(Machine? m)
    {
        Field inventory = new("Инвентарный номер",m?.Inventory), category = new("Категория",m?.Category ?? "Трактор"),
            maker = new("Производитель",m?.Manufacturer), model = new("Модель",m?.Model),
            year = new("Год выпуска",m?.Year.ToString() ?? Today.Year.ToString()),
            hours = new("Начальные моточасы",m?.InitialHours.ToString() ?? "0"),
            km = new("Начальный пробег, км",m?.InitialKm.ToString() ?? "0"),
            commissioned = new("Ввод в эксплуатацию, ГГГГ-ММ-ДД",m?.Commissioned.ToString("yyyy-MM-dd") ?? Today.ToString("yyyy-MM-dd")),
            serial = new("Серийный номер",m?.Serial), registration = new("Государственный номер",m?.Registration),
            location = new("Место хранения",m?.Location), notes = new("Комментарий",m?.Notes),
            purchased = new("Дата покупки, ГГГГ-ММ-ДД",m?.Purchased?.ToString("yyyy-MM-dd")),
            price = new("Первоначальная стоимость, ₽",m is null ? "0" : (m.PurchasePrice / 100m).ToString()),
            specifications = new("Технические характеристики",m?.Specifications);
        var department = Field.Select("Подразделение",Departments,m?.DepartmentId,true);
        var person = Field.Select("Ответственный",People,m?.EmployeeId,true);
        return ShowForm(m is null ? "Добавить технику" : "Карточка техники",
            [inventory,category,maker,model,year,hours,km,commissioned,serial,registration,location,department,person,purchased,price,specifications,notes],
            () => Commit("machine.save",new Machine(m?.Id ?? Guid.NewGuid(),inventory.Value(),category.Value(),maker.Value(),model.Value(),
                year.Int(),hours.Decimal(),km.Decimal(),commissioned.Date(),m?.Status ?? MachineStatus.Ready,
                department.OptionalId(),person.OptionalId(),serial.Value(),registration.Value(),location.Value(),notes.Value(),purchased.OptionalDate(),price.Money(),specifications.Value())));
    }

    private Task EditUsage(Guid? id, Usage? entry = null)
    {
        var machine = Field.Select("Техника",Machines,id);
        var person = Field.Select("Механизатор",People,entry?.EmployeeId ?? State.Machines.Find(x=>x.Id==id)?.EmployeeId);
        var defaultHours = State.Machines.Find(x=>x.Id==machine.OptionalId()) is Machine m ? State.Hours(m) : 0;
        Field start = new("Начало, ГГГГ-ММ-ДД ЧЧ:ММ",entry?.Start.ToString("yyyy-MM-dd HH:mm") ?? $"{Today:yyyy-MM-dd} 08:00"),
            end = new("Окончание, ГГГГ-ММ-ДД ЧЧ:ММ",entry?.End.ToString("yyyy-MM-dd HH:mm") ?? $"{Today:yyyy-MM-dd} 17:00"),
            from = new("Начальные моточасы",entry?.StartHours.ToString() ?? defaultHours.ToString()),
            to = new("Конечные моточасы",entry?.EndHours.ToString() ?? (defaultHours+7).ToString()),
            km = new("Пробег, км",entry?.Kilometers.ToString() ?? "0"),
            area = new("Площадь, га",entry?.Area.ToString() ?? "0"),
            fuel = new("Топливо, л",entry?.FuelLiters.ToString() ?? "0"),
            activity = new("Вид работы",entry?.Operation ?? "Полевые работы");
        return ShowForm("Наработка",[machine,person,start,end,from,to,km,area,fuel,activity],() =>
            Commit("usage.save",new Usage(entry?.Id ?? Guid.NewGuid(),machine.Id(),person.Id(),start.Time(),end.Time(),
                from.Decimal(),to.Decimal(),km.Decimal(),area.Decimal(),fuel.Decimal(),activity.Value())));
    }

    private Task EditRule(Rule? old)
    {
        Field name = new("Название",old?.Name), category = new("Категория (пусто — все)",old?.Category),
            model = new("Модель (пусто — все)",old?.Model), hours = new("Интервал, мч",old?.Hours?.ToString()),
            km = new("Интервал, км",old?.Kilometers?.ToString()), days = new("Интервал, дней",old?.Days?.ToString()),
            month = new("Сезон: месяц",old?.SeasonMonth?.ToString()), day = new("Сезон: день",old?.SeasonDay?.ToString()),
            list = new("Операции через точку с запятой",old?.Checklist), price = new("Плановая стоимость, ₽",old is null ? "0" : (old.PlannedCost/100m).ToString()),
            source = new("Источник",old?.Source ?? "Учебный регламент");
        return ShowForm("Регламент ТО",[name,category,model,hours,km,days,month,day,list,price,source],() =>
            Commit("rule.save",new Rule(old?.Id ?? Guid.NewGuid(),name.Value(),category.Value(),model.Value(),hours.OptionalDecimal(),
                km.OptionalDecimal(),days.OptionalInt(),month.OptionalInt(),day.OptionalInt(),list.Value(),price.Money(),source.Value())));
    }

    private Task ManualWork()
    {
        var machine=Field.Select("Техника",Machines);
        var who=Field.Select("Исполнитель",People,optional:true);
        Field title=new("Работа"), date=new("Назначенная дата",Today.ToString("yyyy-MM-dd")), note=new("Комментарий");
        return ShowForm("Внеплановое ТО",[machine,who,title,date,note],() =>
            Commit("work.manual",new Work(Guid.NewGuid(),machine.Id(),null,who.OptionalId(),title.Value(),WorkStatus.Scheduled,
                date.Date(),null,null,null,0,note.Value())));
    }

    private async Task WorkActions(Guid id)
    {
        var w=State.Work.First(x=>x.Id==id);
        if (w.Status is WorkStatus.Completed or WorkStatus.Cancelled)
        {
            var history=string.Join("\n",State.WorkEvents.Where(x=>x.WorkId==id).Select(x=>$"{Date(x.Date)} · {x.Action}: {x.Reason}"));
            if (await ShellView.DisplayAlertAsync(w.Title,$"Выполнено: {Date(w.Completed)}\n{w.Notes}\n{history}","Документы и фото","Закрыть"))
                await OpenAttachments(w.MachineId,work:w.Id);
            return;
        }
        var rule=State.Rules.Find(x=>x.Id==w.RuleId);
        var choice=await Menu(w.Title,client.CanManage
            ? ["Детали","Документы и фото","Назначить или перенести","Начать","Завершить","Отменить"]
            : ["Детали","Документы и фото","Начать","Завершить"]);
        switch (choice)
        {
            case "Детали":
                await ShellView.DisplayAlertAsync(w.Title,$"{Person(w.EmployeeId)}\nИсточник: {rule?.Source}\nОперации: {rule?.Checklist}\n{w.Notes}","Закрыть");
                break;
            case "Документы и фото": await OpenAttachments(w.MachineId,work:w.Id); break;
            case "Назначить или перенести":
                var person=Field.Select("Исполнитель",People,w.EmployeeId,true);
                Field date=new("Назначенная дата",w.Assigned?.ToString("yyyy-MM-dd") ?? Today.ToString("yyyy-MM-dd")),
                    reason=new("Причина");
                await ShowForm("Назначение ТО",[person,date,reason],()=>Commit("work.schedule",new Schedule(id,person.OptionalId(),date.Date(),reason.Value())));
                break;
            case "Начать":
                await Commit("work.status",new StatusChange(id,"InProgress","Работа начата")); break;
            case "Завершить":
                var part=Field.Select("Использованная запчасть",Parts,optional:true);
                Field quantity=new("Количество", "1"), cost=new("Затраты на работу, ₽","0"), notes=new("Результат и выполненные пункты");
                await ShowForm("Завершение ТО",[cost,notes,part,quantity],() =>
                    Commit("work.complete",new Complete(id,cost.Money(),notes.Value(),part.OptionalId() is Guid p ? [new(p,quantity.Int())] : [])));
                break;
            case "Отменить":
                Field why = new("Причина отмены");
                await ShowForm("Отмена ТО",[why],()=>Commit("work.status",new StatusChange(id,"Cancelled",why.Value())));
                break;
        }
    }

    private async Task RepairActions(Guid id)
    {
        var repair=State.Repairs.Find(x=>x.Id==id) ?? throw new RuleViolation("Заявка не найдена.");
        var action=await Menu(repair.Description,repair.Status==RepairStatus.Closed
            ? ["Документы и фото"] : ["Редактировать","Документы и фото"]);
        if (action=="Редактировать") await EditRepair(repair.MachineId,repair);
        if (action=="Документы и фото") await OpenAttachments(repair.MachineId,repair:repair.Id);
    }

    private Task EditRepair(Guid? id, Repair? r = null)
    {
        var machine=Field.Select("Техника",Machines,id);
        var person=Field.Select("Ответственный",People,r?.EmployeeId,true);
        Field issue=new("Описание неисправности",r?.Description), status=new("Состояние: 0 открыта, 1 в работе, 2 закрыта",r is null ? "0" : ((int)r.Status).ToString()),
            cost=new("Стоимость, ₽",r is null ? "0" : (r.Cost/100m).ToString());
        return ShowForm("Заявка на ремонт",[machine,person,issue,status,cost],() =>
        {
            var next=(RepairStatus)status.Int();
            return Commit("repair.save",new Repair(r?.Id ?? Guid.NewGuid(),machine.Id(),person.OptionalId(),issue.Value(),
                r?.Opened ?? Today,next==RepairStatus.Closed ? Today : null,next,cost.Money()));
        });
    }

    private Task EditPart(Part? p)
    {
        Field code=new("Артикул",p?.Code), name=new("Название",p?.Name), unit=new("Единица",p?.Unit ?? "шт."),
            initial=new("Начальный остаток",p?.Opening.ToString() ?? "0"), min=new("Минимум",p?.Minimum.ToString() ?? "0"),
            price=new("Цена за единицу, ₽",p is null ? "0" : (p.UnitPrice/100m).ToString());
        var supplier=Field.Select("Поставщик",State.Suppliers.Select(x=>new Choice(x.Id,x.Name)),p?.SupplierId,true);
        return ShowForm("Запчасть",[code,name,unit,initial,min,price,supplier],()=>Commit("part.save",
            new Part(p?.Id ?? Guid.NewGuid(),code.Value(),name.Value(),unit.Value(),initial.Int(),min.Int(),price.Money(),supplier.OptionalId())));
    }

    private async Task PartActions(Guid id)
    {
        var p=State.Parts.First(x=>x.Id==id);
        switch (await Menu(p.Name,"Редактировать","Приход","Резерв для ТО","Снять резерв"))
        {
            case "Редактировать": await EditPart(p);break;
            case "Приход":
                Field number=new("Количество"), cost=new("Стоимость закупки, ₽","0");
                await ShowForm("Приход",[number,cost],()=>Commit("stock.receive",new StockMove(Guid.NewGuid(),id,number.Int(),"",
                    null,null,cost.Money(),Today)));break;
            case "Резерв для ТО":
                var task=Field.Select("Работа ТО",State.Work.Where(x=>x.Status is WorkStatus.Scheduled or WorkStatus.InProgress)
                    .Select(x=>new Choice(x.Id,$"{MachineName(x.MachineId)} · {x.Title}")));
                Field qty=new("Количество");
                await ShowForm("Резерв",[task,qty],()=>Commit("stock.reserve",new Reservation(Guid.NewGuid(),id,qty.Int(),task.Id(),false)));break;
            case "Снять резерв":
                var reserve=Field.Select("Резерв",State.Reservations.Where(x=>x.PartId==id && !x.Released)
                    .Select(x=>new Choice(x.Id,$"{x.Quantity} {p.Unit} · {x.WorkId.ToString()[..8]}")));
                await ShowForm("Снять резерв",[reserve],()=>Commit("stock.release",reserve.Id()));break;
        }
    }

    private Task EditEmployee(Employee? old)
    {
        var dep=Field.Select("Подразделение",Departments,old?.DepartmentId);
        Field n=new("ФИО",old?.Name), pos=new("Должность",old?.Position), phone=new("Телефон",old?.Phone);
        return ShowForm("Сотрудник",[n,pos,dep,phone],()=>Commit("employee.save",new Employee(old?.Id ?? Guid.NewGuid(),n.Value(),pos.Value(),dep.Id(),phone.Value())));
    }
    private Task EditDepartment(Department? old)
    {
        Field n=new("Название подразделения",old?.Name);
        return ShowForm("Подразделение",[n],()=>Commit("department.save",new Department(old?.Id ?? Guid.NewGuid(),n.Value())));
    }
    private Task EditSupplier(Supplier? old)
    {
        Field n=new("Название поставщика",old?.Name), contact=new("Контакты",old?.Contact);
        return ShowForm("Поставщик",[n,contact],()=>Commit("supplier.save",new Supplier(old?.Id ?? Guid.NewGuid(),n.Value(),contact.Value())));
    }
    private Task EnterExpense()
    {
        var m=Field.Select("Техника",Machines);
        Field type=new("Категория","Топливо"), cost=new("Расход, ₽"), fuel=new("Топливо, л","0"),
            date=new("Дата",Today.ToString("yyyy-MM-dd"));
        return ShowForm("Расход",[m,type,date,cost,fuel],()=>Commit("expense.add",new Expense(Guid.NewGuid(),m.Id(),date.Date(),type.Value(),cost.Money(),fuel.Decimal())));
    }

    public async Task Connect()
    {
        Field address=new("Адрес HTTPS"), login=new("Пользователь"), password=new("Пароль",password:true);
        await ShowForm("Подключение",[address,login,password],async () =>
        {
            await client.Connect(address.Value(),login.Value(),password.Text ?? "");
            await Refresh();
        });
    }
    public async Task Synchronize(bool acceptServer = false)
    {
        if (acceptServer && !await ShellView.DisplayAlertAsync("Конфликт версий",
            "Заменить локальные данные серверной версией? Неотправленные операции будут удалены из этой копии.",
            "Заменить", "Отмена")) return;
        int sent;
        try { sent = await client.Synchronize(acceptServer); }
        catch (Exception e)
        {
            AddNotice("Ошибка синхронизации",Explain(e));
            throw;
        }
        await Refresh();
        await ShellView.DisplayAlertAsync("Синхронизация",$"Отправлено: {sent}. Версия данных: {State.Revision}.","Закрыть");
    }
    public async Task Demo() { await client.Demo(); await Refresh(); }
}
