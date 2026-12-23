using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroFleet.Contracts;
using AgroFleet.Domain;

namespace AgroFleet.Application;

public sealed record Schedule(Guid WorkId, Guid? EmployeeId, DateOnly Date, string Reason, int? StartMinute = null, int? PlannedMinutes = null);
public sealed record Complete(Guid WorkId, long Cost, string Notes, List<Consumption>? Materials = null,
    int? ActualMinutes = null, string[]? Checked = null, string? Exception = null);
public sealed record Consumption(Guid PartId, int Quantity);
public sealed record StatusChange(Guid Id, string Status, string Reason);
public sealed record Batch(List<Operation> Items);
public sealed record RepairComplete(Repair Repair, List<Consumption> Materials);
public sealed record StockAdjustment(Guid PartId, int Count, string Reason);
public sealed record StockIssue(Guid PartId, int Count, string Reason);

public sealed class FleetOperations
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly MaintenancePlanningService planner = new();

    public static Operation New<T>(Fleet fleet, string kind, T payload, DateOnly today) =>
        new(Guid.NewGuid(), fleet.Revision, kind, JsonSerializer.SerializeToElement(payload, Json), today);

    public void Apply(Fleet f, Operation op, string actor)
    {
        Require(op.Id != Guid.Empty && op.Day.Year is >= 1950 and <= 2200, "Некорректная операция.");
        if (op.ExpectedRevision != f.Revision)
            throw new ConflictException(f.Revision);
        if (op.Kind == "batch")
        {
            var batch = Read<Batch>(op);
            Require(batch.Items.Count is > 0 and <= 100, "Пакет должен содержать от 1 до 100 операций.");
            Require(batch.Items.All(x => x.Kind != "batch"), "Вложенные пакеты недопустимы.");
            foreach (var item in batch.Items) Change(f, item with { Day = op.Day });
        }
        else Change(f, op);
        f.Revision++;
        f.Audit.Add(new(op.Id, new DateTimeOffset(op.Day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), actor, op.Kind));
    }

    private void Change(Fleet f, Operation op)
    {
        switch (op.Kind)
        {
            case "settings.save":
                var policy=Read<PlanningPolicy>(op);
                Require(policy.Id==PlanningPolicy.Key && policy.AveragingDays is >=2 and <=366 &&
                    policy.WarningDays is >=1 and <=90 && policy.WarningPercent is >=1 and <=50 &&
                    policy.DowntimeKopecksPerHour is >=0 and <=1000000000, "Проверьте параметры планирования.");
                Replace(f.Settings,policy,x=>x.Id);
                break;
            case "attachment.add":
                f.Attachments.Add(AttachmentFiles.Validate(Read<Attachment>(op),f,op.Day));
                break;
            case "attachment.remove":
                var fileId = Read<Guid>(op);
                Require(f.Attachments.RemoveAll(x => x.Id == fileId) == 1, "Вложение не найдено.");
                break;
            case "machine.save": SaveMachine(f, Read<Machine>(op), op.Day); break;
            case "machine.archive":
                var arch = FindMachine(f, Read<Guid>(op));
                Require(!f.Work.Any(w => w.MachineId == arch.Id && IsActive(w)) &&
                    !f.Repairs.Any(r => r.MachineId == arch.Id && r.Active),
                    "Завершите или отмените открытые работы перед архивированием.");
                Replace(f.Machines, arch with { Status = MachineStatus.Archived }, x => x.Id);
                break;
            case "usage.save": SaveUsage(f, Read<Usage>(op), op.Day); break;
            case "rule.save": SaveRule(f, Read<Rule>(op), op.Day); break;
            case "work.manual":
                var work = Read<Work>(op);
                OpenMachine(f, work.MachineId); Required(work.Title, "Название работы", 120);
                Require(work.Assigned is not null && work.RuleId is null && work.Status == WorkStatus.Scheduled &&
                    work.Completed is null && !f.Work.Any(w => w.Id == work.Id), "Некорректная ручная задача.");
                CheckEmployee(f, work.EmployeeId);
                CheckSchedule(f,work);
                f.Work.Add(work with { Cost = 0, CompletionHours = null, CompletionKm = null, ActualMinutes=null,
                    ChecklistSnapshot="", ChecklistEvidence="" });
                AddHistory(f, op, work.Id, "Запланировано", work.Notes);
                break;
            case "work.schedule":
                var schedule = Read<Schedule>(op);
                var scheduled = ActiveWork(f, schedule.WorkId);
                CheckEmployee(f, schedule.EmployeeId);
                Required(schedule.Reason, "Причина назначения или переноса", 400);
                var assigned=scheduled with { Assigned=schedule.Date, EmployeeId=schedule.EmployeeId,
                    StartMinute=schedule.StartMinute, PlannedMinutes=schedule.PlannedMinutes ?? scheduled.PlannedMinutes };
                CheckSchedule(f,assigned);
                Replace(f.Work,assigned,x=>x.Id);
                AddHistory(f, op, scheduled.Id, "Назначено", schedule.Reason);
                break;
            case "work.status":
                var update = Read<StatusChange>(op);
                var old = ActiveWork(f, update.Id);
                Require(Enum.TryParse<WorkStatus>(update.Status, out var status) &&
                    (status == WorkStatus.Cancelled || status == WorkStatus.InProgress && old.Status == WorkStatus.Scheduled),
                    "Недопустимый статус работы.");
                if (status == WorkStatus.Cancelled) Required(update.Reason, "Причина отмены", 400);
                if (status == WorkStatus.InProgress)
                    Require(!f.Work.Any(w=>w.Id!=old.Id && w.Status==WorkStatus.InProgress &&
                        (w.MachineId==old.MachineId || old.EmployeeId.HasValue && w.EmployeeId==old.EmployeeId)) &&
                        !f.Repairs.Any(r=>r.MachineId==old.MachineId && r.Status is RepairStatus.InProgress or RepairStatus.Inspection),
                        "Конфликт расписания: машина или исполнитель уже заняты.");

                Replace(f.Work, old with { Status = status }, x => x.Id);
                if (status == WorkStatus.Cancelled) Release(f, old.Id);
                UpdateMachineStatus(f,FindMachine(f,old.MachineId));
                AddHistory(f, op, old.Id, update.Status, update.Reason);
                break;
            case "work.complete": CompleteWork(f, op, Read<Complete>(op)); break;
            case "repair.save": SaveRepair(f, Read<Repair>(op), op.Day); break;
            case "repair.complete":
                var repair=Read<RepairComplete>(op);
                Require(repair.Repair.Status==RepairStatus.Closed,"Для списания ремонта завершите заявку.");
                SaveRepair(f,repair.Repair,op.Day);
                Consume(f,op,repair.Materials,repair:repair.Repair.Id);
                break;
            case "part.save":
                var part = Read<Part>(op);
                Required(part.Name, "Название запчасти", 120); Required(part.Code, "Артикул", 60);
                Require(part.Id != Guid.Empty && part.Opening >= 0 && part.Minimum >= 0 && part.UnitPrice >= 0,
                    "Проверьте характеристики запчасти.");
                Require(!f.Parts.Any(p => p.Id != part.Id && p.Code.Equals(part.Code, StringComparison.OrdinalIgnoreCase)),
                    "Такой артикул уже существует.");
                var existing = f.Parts.Find(p => p.Id == part.Id);
                Require(existing is null || existing.Opening == part.Opening, "Начальный остаток нельзя менять после создания.");
                Require(part.SupplierId is null || f.Suppliers.Any(s => s.Id == part.SupplierId), "Поставщик не найден.");
                Require((part.Category?.Length ?? 0)<=100 && (part.Location?.Length ?? 0)<=160 &&
                    (part.CompatibleModels?.Length ?? 0)<=500, "Проверьте длину полей запчасти.");
                Replace(f.Parts, part with {Category=part.Category??"", Location=part.Location??"", CompatibleModels=part.CompatibleModels??""}, x => x.Id);
                if (existing is not null && existing.UnitPrice!=part.UnitPrice)
                    f.Stock.Add(new(StableId(op.Id,"price"),part.Id,0,"Изменение учётной цены",null,null,part.UnitPrice,op.Day));

                break;
            case "stock.receive":
                var incoming = Read<StockMove>(op);
                Require(incoming.Delta > 0 && incoming.Cost >= 0 && f.Parts.Any(p => p.Id == incoming.PartId),
                    "Для прихода укажите существующую запчасть и положительное количество.");
                Require(!f.Stock.Any(s => s.Id == incoming.Id), "Такой приход уже зарегистрирован.");
                f.Stock.Add(incoming with { Kind = "Приход", Day = op.Day, WorkId = null, RepairId = null });
                break;
            case "stock.adjust":
                var observed=Read<StockAdjustment>(op);
                var counted=Get(f.Parts,observed.PartId,x=>x.Id,"Запчасть");
                Required(observed.Reason,"Основание инвентаризации",150);
                int delta=checked(observed.Count-f.Balance(counted));
                Require(observed.Count>=0 && f.Available(counted)+delta>=0,
                    "Фактический остаток не может быть меньше количества в действующих резервах.");
                f.Stock.Add(new(StableId(op.Id,"inventory"),counted.Id,delta,"Инвентаризация: "+observed.Reason,null,null,0,op.Day));
                break;
            case "stock.issue":
                var issue=Read<StockIssue>(op);
                Required(issue.Reason,"Основание списания",150);
                Consume(f,op,[new(issue.PartId,issue.Count)],kind:"Списание: "+issue.Reason);
                break;
            case "stock.reserve":
                var reservation = Read<Reservation>(op);
                ActiveWork(f, reservation.WorkId);
                var held = Get(f.Parts, reservation.PartId, p => p.Id, "Запчасть");
                Require(reservation.Quantity > 0 && f.Available(held) >= reservation.Quantity &&
                    !f.Reservations.Any(x => x.Id == reservation.Id), "Недостаточно свободного остатка или резерв уже существует.");
                f.Reservations.Add(reservation with { Released = false });
                break;
            case "stock.release":
                var previous = Get(f.Reservations, Read<Guid>(op), r => r.Id, "Резерв");
                Replace(f.Reservations, previous with { Released = true }, r => r.Id); break;
            case "department.save":
                var department = Read<Department>(op);
                Required(department.Name, "Подразделение", 100); Replace(f.Departments, department, x => x.Id); break;
            case "employee.save":
                var employee = Read<Employee>(op);
                Required(employee.Name, "ФИО", 130);
                Get(f.Departments, employee.DepartmentId, x => x.Id, "Подразделение");
                Replace(f.Employees, employee, x => x.Id); break;
            case "supplier.save":
                var supplier = Read<Supplier>(op);
                Required(supplier.Name, "Поставщик", 130);
                Replace(f.Suppliers, supplier, x => x.Id); break;
            case "expense.add":
                var e = Read<Expense>(op);
                var expenseMachine = FindMachine(f, e.MachineId);
                Required(e.Category, "Тип расхода", 90);
                Require(e.Day <= op.Day && e.Amount >= 0 && e.FuelLiters >= 0 && (e.Amount > 0 || e.FuelLiters > 0) &&
                    !f.Expenses.Any(x => x.Id == e.Id), "Проверьте расход и дату операции.");
                if (e.FuelKind is not null || e.FuelUnitPrice is not null || e.MeterHours is not null || e.EmployeeId is not null)
                {
                    Require(expenseMachine.Status != MachineStatus.Archived, "Для архивной техники заправки закрыты.");
                    Require(e.Day >= expenseMachine.Commissioned, "Заправка раньше ввода техники в эксплуатацию.");
                    if (e.EmployeeId is not Guid employeeId || e.FuelUnitPrice is not long unitPrice || e.FuelKind is not string fuelKind)
                        throw new RuleViolation("Укажите вид ГСМ, цену за литр и сотрудника.");
                    Get(f.Employees, employeeId, x => x.Id, "Сотрудник");
                    var amount = FuelAccounting.Amount(e.FuelLiters, unitPrice);
                    Require(e.MeterHours is null or >= 0 && e.Amount == amount,
                        "Проверьте наработку и расчёт стоимости заправки.");
                    e = e with { FuelKind = fuelKind.Trim(), Category = "Топливо" };
                    Required(e.FuelKind, "Вид ГСМ", 60);
                }
                f.Expenses.Add(e); break;
            case "plan.refresh":
                foreach (var machine in f.Machines.Where(m => m.Status != MachineStatus.Archived)) PlanFor(f, machine, op.Day);
                break;
            default: throw new RuleViolation("Неизвестная операция.");
        }
    }

    private void SaveMachine(Fleet f, Machine m, DateOnly today)
    {
        Required(m.Inventory, "Инвентарный номер", 40); Required(m.Model, "Модель", 100);
        Required(m.Category, "Категория", 100); Required(m.Manufacturer, "Производитель", 100);
        Require((m.Specifications?.Length ?? 0) <= 2400, "Характеристики ограничены 2400 символами.");
        Require(m.Id != Guid.Empty && m.Year >= 1900 && m.Year <= today.Year + 1 &&
            m.InitialHours >= 0 && m.InitialKm >= 0 && m.Commissioned <= today && m.PurchasePrice >= 0 &&
            (m.Purchased is null || m.Purchased <= m.Commissioned) && Enum.IsDefined(m.Status),
            "Проверьте даты, год выпуска, наработку и стоимость.");
        Require(m.Status != MachineStatus.Archived, "Для снятия с учёта используйте архивирование.");
        CheckEmployee(f, m.EmployeeId);
        Require(m.DepartmentId is null || f.Departments.Any(d => d.Id == m.DepartmentId), "Подразделение не найдено.");
        var inventory = m.Inventory.Trim().ToUpperInvariant();
        Require(!f.Machines.Any(x => x.Id != m.Id && x.Inventory == inventory), "Инвентарный номер уже используется.");
        var old = f.Machines.Find(x => x.Id == m.Id);
        if (old is not null)
        {
            Require(old.Status != MachineStatus.Archived, "Карточка находится в архиве.");
            if (f.Usage.Any(x => x.MachineId == m.Id) || f.Work.Any(x => x.MachineId == m.Id && x.Completed != null))
                Require(old.InitialHours == m.InitialHours && old.InitialKm == m.InitialKm && old.Commissioned == m.Commissioned,
                    "Начальные показания и дата зафиксированы после регистрации истории.");
        }
        var saved = m with { Inventory = inventory, Specifications=m.Specifications ?? "" };
        Replace(f.Machines, saved, x => x.Id);
        PlanFor(f, saved, today);
    }

    private void SaveUsage(Fleet f, Usage u, DateOnly today)
    {
        var m = OpenMachine(f, u.MachineId);
        CheckEmployee(f, u.EmployeeId);
        Require(u.Id != Guid.Empty && u.Start >= m.Commissioned.ToDateTime(TimeOnly.MinValue) &&
            u.End > u.Start && DateOnly.FromDateTime(u.End) <= today && u.StartHours >= m.InitialHours &&
            u.EndHours >= u.StartHours && u.Kilometers >= 0 && u.Area >= 0 && u.FuelLiters >= 0,
            "Проверьте даты смены, показания и объёмы.");
        var before = f.Usage.Find(x => x.Id == u.Id);
        Require(before is null || before.MachineId == u.MachineId, "Нельзя поменять технику в существующей смене.");
        foreach (var other in f.Usage.Where(x => x.MachineId == u.MachineId && x.Id != u.Id))
            Require(other.End <= u.Start ? other.EndHours <= u.StartHours :
                u.End <= other.Start && u.EndHours <= other.StartHours,
                "Смена пересекается с другой записью или нарушает последовательность счётчика.");
        Replace(f.Usage, u, x => x.Id);
        PlanFor(f, m, today);
    }

    private void SaveRule(Fleet f, Rule r, DateOnly today)
    {
        Required(r.Name, "Регламент", 100); Required(r.Source, "Источник регламента", 300);
        Require(r.Id != Guid.Empty && (r.Hours > 0 || r.Kilometers > 0 || r.Days > 0 || r.SeasonMonth != null) &&
            (r.Hours is null or > 0) && (r.Kilometers is null or > 0) && (r.Days is null or (> 0 and <= 36500)) &&
            (r.SeasonMonth is null && r.SeasonDay is null ||
             r.SeasonMonth is >= 1 and <= 12 && r.SeasonDay is >= 1 and <= 31 &&
             r.SeasonDay <= DateTime.DaysInMonth(2000, r.SeasonMonth.Value)) && r.PlannedCost >= 0 &&
            r.EstimatedMinutes is >=1 and <=1440 && Checklist.Parse(r.Checklist).All(x=>x.Length<=150) &&
            Checklist.Parse(r.Checklist).Length<=20,
            "Регламент должен иметь положительный интервал или сезонную дату.");
        Replace(f.Rules, r, x => x.Id);
        foreach (var m in f.Machines.Where(x => x.Status != MachineStatus.Archived && planner.Applies(r, x)))
            PlanFor(f, m, today);
    }

    private void CompleteWork(Fleet f, Operation op, Complete c)
    {
        var work = ActiveWork(f, c.WorkId);
        var machine = OpenMachine(f, work.MachineId);
        Require(c.Cost >= 0 && (c.ActualMinutes is null or (>=1 and <=20160)), "Проверьте стоимость и длительность работ.");
        string[] required = Checklist.Required(f,work);
        var checkedItems = (c.Checked ?? []).ToHashSet(StringComparer.Ordinal);
        Require(checkedItems.All(x=>required.Contains(x,StringComparer.Ordinal)), "В чек-листе есть неизвестные пункты.");
        var missing = required.Where(x=>!checkedItems.Contains(x)).ToArray();
        if (missing.Length>0) Required(c.Exception,"Причина невыполнения обязательных пунктов",400);
        string evidence=string.Join("\n",required.Select(x=>checkedItems.Contains(x) ? $"Выполнено: {x}" : $"Исключение: {x}"));
        if (missing.Length>0) evidence+=$"\nПричина: {c.Exception}";

        Release(f, work.Id);
        Consume(f,op,c.Materials ?? [],work:work.Id);
        Replace(f.Work, work with { Status = WorkStatus.Completed, Completed = op.Day,
            CompletionHours = f.Hours(machine), CompletionKm = f.Kilometers(machine), Cost = c.Cost, Notes = c.Notes,
            ActualMinutes=c.ActualMinutes, ChecklistSnapshot=string.Join(";",required), ChecklistEvidence=evidence }, x => x.Id);
        AddHistory(f, op, work.Id, "Выполнено", c.Notes);
        UpdateMachineStatus(f,machine);
        PlanFor(f, machine, op.Day);
    }

    private void PlanFor(Fleet f, Machine m, DateOnly today)
    {
        foreach (var r in f.Rules.Where(r => planner.Applies(r, m)))
        {
            if (f.Work.Any(w => w.MachineId == m.Id && w.RuleId == r.Id && IsActive(w))) continue;
            var count = f.Work.Count(w => w.MachineId == m.Id && w.RuleId == r.Id);
            var id = StableId(m.Id, $"{r.Id}:{count}");
            f.Work.Add(new(id, m.Id, r.Id, m.EmployeeId, r.Name, WorkStatus.Scheduled,
                null, null, null, null, 0, "",PlannedMinutes:r.EstimatedMinutes,ChecklistSnapshot:r.Checklist,PlannedCost:r.PlannedCost));
        }
    }

    private static void SaveRepair(Fleet f, Repair r, DateOnly today)
    {
        var m = OpenMachine(f, r.MachineId);
        CheckEmployee(f,r.EmployeeId);
        CheckEmployee(f,r.ReportedBy);
        Required(r.Description,"Описание неисправности",500);
        Require(Enum.IsDefined(r.Status) && Enum.IsDefined(r.Severity) && r.Opened<=today && r.Cost>=0 &&
            (r.Started is null || r.Started>=r.Opened && r.Started<=today) && r.DowntimeHours is null or (>=0 and <=87600) &&
            (r.Active ? r.Closed is null : r.Closed>=r.Opened && r.Closed<=today && (r.Started is null || r.Closed>=r.Started)),
            "Проверьте даты, длительность простоя и состояние ремонта.");
        Require((r.Cause?.Length ?? 0)<=600 && (r.SuspectedCause?.Length ?? 0)<=600 && (r.Result?.Length ?? 0)<=800,
            "Сократите сведения о причине или результате ремонта.");
        var old = f.Repairs.Find(x=>x.Id==r.Id);
        Require(old is null ? r.Status==RepairStatus.Open :
            old.MachineId==r.MachineId && old.Opened==r.Opened && old.Active && AllowedRepairStage(old.Status,r.Status),
            "Переход между состояниями ремонта недопустим.");
        if (r.Status==RepairStatus.Cancelled) Required(r.Result,"Причина отмены",800);
        if (r.Status==RepairStatus.Closed) Required(r.Result,"Результат ремонта",800);
        if (r.Status==RepairStatus.InProgress)
            Require(!f.Work.Any(w=>w.MachineId==r.MachineId && w.Status==WorkStatus.InProgress),
                "Конфликт расписания: на машине есть активное обслуживание.");
        Replace(f.Repairs,r with {ReportedBy=old is not null ? old.ReportedBy : r.ReportedBy,
            Cause=r.Cause??"",Result=r.Result??"",SuspectedCause=r.SuspectedCause??""},x=>x.Id);
        UpdateMachineStatus(f,m);
    }

    private static bool AllowedRepairStage(RepairStatus current,RepairStatus next) =>
        current==next || next==RepairStatus.Cancelled || current switch
        {
            RepairStatus.Open => next is RepairStatus.Diagnostics or RepairStatus.InProgress or RepairStatus.Closed,
            RepairStatus.Diagnostics => next is RepairStatus.WaitingParts or RepairStatus.Scheduled or RepairStatus.InProgress,
            RepairStatus.WaitingParts => next is RepairStatus.Scheduled or RepairStatus.InProgress,
            RepairStatus.Scheduled => next is RepairStatus.InProgress or RepairStatus.WaitingParts,
            RepairStatus.InProgress => next is RepairStatus.WaitingParts or RepairStatus.Inspection or RepairStatus.Closed,
            RepairStatus.Inspection => next is RepairStatus.Closed or RepairStatus.InProgress,
            _ => false
        };

    private static void Consume(Fleet f,Operation op,IEnumerable<Consumption> materials,Guid? work=null,
        Guid? repair=null,string kind="Списание")
    {
        var requests=materials.GroupBy(x=>x.PartId).Select(g=>
        {
            Require(g.All(x=>x.Quantity>0),"Количество должно быть положительным.");
            return (Part:Get(f.Parts,g.Key,x=>x.Id,"Запчасть"), Count:g.Sum(x=>x.Quantity));
        }).ToArray();
        foreach (var row in requests)
            Require(f.Available(row.Part)>=row.Count,$"Недостаточный остаток: {row.Part.Name}.");
        foreach (var (part,quantity) in requests)
            f.Stock.Add(new(StableId(op.Id,part.Id.ToString()),part.Id,-quantity,kind,
                work,repair,checked(quantity*part.UnitPrice),op.Day));
    }

    private static void CheckSchedule(Fleet f,Work next)
    {
        Require(next.PlannedMinutes is >=1 and <=1440 && (next.StartMinute is null or (>=0 and <=1439)) &&
            (next.StartMinute is null || next.StartMinute+next.PlannedMinutes<=1440), "Укажите время работы в пределах одного дня.");
        if (next.Assigned is null) return;
        var conflicting=f.Work.FirstOrDefault(x=>x.Id!=next.Id && IsActive(x) && x.Assigned==next.Assigned &&
            (x.MachineId==next.MachineId || next.EmployeeId.HasValue && x.EmployeeId==next.EmployeeId) &&
            (x.StartMinute is null || next.StartMinute is null ||
             x.StartMinute<next.StartMinute+next.PlannedMinutes && next.StartMinute<x.StartMinute+x.PlannedMinutes));
        Require(conflicting is null,$"Конфликт расписания: «{conflicting?.Title}» использует ту же технику или исполнителя.");
    }

    private static void UpdateMachineStatus(Fleet f,Machine machine)
    {
        if (machine.Status==MachineStatus.Archived) return;
        var status = f.Repairs.Any(x=>x.MachineId==machine.Id && x.Active) ? MachineStatus.Repair :
            f.Work.Any(x=>x.MachineId==machine.Id && x.Status==WorkStatus.InProgress) ? MachineStatus.Service : MachineStatus.Ready;
        Replace(f.Machines,machine with { Status=status },x=>x.Id);
    }

    private static void AddHistory(Fleet f, Operation op, Guid workId, string action, string reason) =>
        f.WorkEvents.Add(new(StableId(op.Id, action), workId, op.Day, action, reason));
    private static void Release(Fleet f, Guid workId)
    {
        for (int i = 0; i < f.Reservations.Count; i++)
            if (f.Reservations[i].WorkId == workId) f.Reservations[i] = f.Reservations[i] with { Released = true };
    }

    private static Guid StableId(Guid source, string detail) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{source}:{detail}")).AsSpan(0, 16));
    private static bool IsActive(Work w) => w.Status is WorkStatus.Scheduled or WorkStatus.InProgress;
    private static Work ActiveWork(Fleet f, Guid id)
    {
        var work = Get(f.Work, id, x => x.Id, "Работа");
        Require(IsActive(work), "Работа уже закрыта.");
        return work;
    }
    private static void CheckEmployee(Fleet f, Guid? id) =>
        Require(id is null || f.Employees.Any(e => e.Id == id), "Сотрудник не найден.");
    private static Machine FindMachine(Fleet f, Guid id) => Get(f.Machines, id, x => x.Id, "Техника");
    private static Machine OpenMachine(Fleet f, Guid id)
    {
        var m = FindMachine(f, id);
        Require(m.Status != MachineStatus.Archived, "Техника находится в архиве.");
        return m;
    }
    private static void Required(string? value, string name, int maximum) =>
        Require(!string.IsNullOrWhiteSpace(value) && value.Length <= maximum, $"{name}: заполните поле, максимум {maximum} символов.");
    private static void Require(bool ok, string error)
    {
        if (!ok) throw new RuleViolation(error);
    }
    private static T Get<T>(IEnumerable<T> rows, Guid id, Func<T, Guid> key, string name) where T : class =>
        rows.FirstOrDefault(x => key(x) == id) ?? throw new RuleViolation($"{name}: запись не найдена.");
    private static void Replace<T>(List<T> rows, T entry, Func<T, Guid> key)
    {
        Require(key(entry) != Guid.Empty, "Идентификатор записи пуст.");
        var index = rows.FindIndex(x => key(x) == key(entry));
        if (index >= 0) rows[index] = entry; else rows.Add(entry);
    }
    public static T Read<T>(Operation op) => op.Body.Deserialize<T>(Json) ??
        throw new RuleViolation("Некорректные данные операции.");
}

public sealed class ConflictException(long revision) : Exception("Состояние изменилось на другом устройстве.")
{
    public long Revision { get; } = revision;
}
