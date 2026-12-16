using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroFleet.Contracts;
using AgroFleet.Domain;

namespace AgroFleet.Application;

public sealed record Schedule(Guid WorkId, Guid? EmployeeId, DateOnly Date, string Reason);
public sealed record Complete(Guid WorkId, long Cost, string Notes, List<Consumption>? Materials = null);
public sealed record Consumption(Guid PartId, int Quantity);
public sealed record StatusChange(Guid Id, string Status, string Reason);
public sealed record Batch(List<Operation> Items);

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
                    !f.Repairs.Any(r => r.MachineId == arch.Id && r.Status != RepairStatus.Closed),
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
                f.Work.Add(work with { Cost = 0, CompletionHours = null, CompletionKm = null });
                AddHistory(f, op, work.Id, "Запланировано", work.Notes);
                break;
            case "work.schedule":
                var schedule = Read<Schedule>(op);
                var scheduled = ActiveWork(f, schedule.WorkId);
                CheckEmployee(f, schedule.EmployeeId);
                Required(schedule.Reason, "Причина назначения или переноса", 400);
                Replace(f.Work, scheduled with { Assigned = schedule.Date, EmployeeId = schedule.EmployeeId }, x => x.Id);
                AddHistory(f, op, scheduled.Id, "Назначено", schedule.Reason);
                break;
            case "work.status":
                var update = Read<StatusChange>(op);
                var old = ActiveWork(f, update.Id);
                Require(Enum.TryParse<WorkStatus>(update.Status, out var status) &&
                    (status == WorkStatus.Cancelled || status == WorkStatus.InProgress && old.Status == WorkStatus.Scheduled),
                    "Недопустимый статус работы.");
                if (status == WorkStatus.Cancelled) Required(update.Reason, "Причина отмены", 400);
                Replace(f.Work, old with { Status = status }, x => x.Id);
                if (status == WorkStatus.Cancelled) Release(f, old.Id);
                AddHistory(f, op, old.Id, update.Status, update.Reason);
                break;
            case "work.complete": CompleteWork(f, op, Read<Complete>(op)); break;
            case "repair.save": SaveRepair(f, Read<Repair>(op), op.Day); break;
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
                Replace(f.Parts, part, x => x.Id);
                break;
            case "stock.receive":
                var incoming = Read<StockMove>(op);
                Require(incoming.Delta > 0 && incoming.Cost >= 0 && f.Parts.Any(p => p.Id == incoming.PartId),
                    "Для прихода укажите существующую запчасть и положительное количество.");
                Require(!f.Stock.Any(s => s.Id == incoming.Id), "Такой приход уже зарегистрирован.");
                f.Stock.Add(incoming with { Kind = "Приход", Day = op.Day, WorkId = null, RepairId = null });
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
                FindMachine(f, e.MachineId);
                Required(e.Category, "Тип расхода", 90);
                Require(e.Day <= op.Day && e.Amount >= 0 && e.FuelLiters >= 0 && (e.Amount > 0 || e.FuelLiters > 0) &&
                    !f.Expenses.Any(x => x.Id == e.Id), "Проверьте расход и дату операции.");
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
             r.SeasonDay <= DateTime.DaysInMonth(2000, r.SeasonMonth.Value)) && r.PlannedCost >= 0,
            "Регламент должен иметь положительный интервал или сезонную дату.");
        Replace(f.Rules, r, x => x.Id);
        foreach (var m in f.Machines.Where(x => x.Status != MachineStatus.Archived && planner.Applies(r, x)))
            PlanFor(f, m, today);
    }

    private void CompleteWork(Fleet f, Operation op, Complete c)
    {
        var work = ActiveWork(f, c.WorkId);
        var machine = OpenMachine(f, work.MachineId);
        Require(c.Cost >= 0, "Стоимость не может быть отрицательной.");
        Release(f, work.Id);
        foreach (var entry in (c.Materials ?? []).GroupBy(x => x.PartId))
        {
            Require(entry.All(x => x.Quantity > 0), "Количество должно быть положительным.");
            var part = Get(f.Parts, entry.Key, x => x.Id, "Запчасть");
            var quantity = entry.Sum(x => x.Quantity);
            Require(f.Available(part) >= quantity, $"Недостаточный остаток: {part.Name}.");
            f.Stock.Add(new(StableId(op.Id, part.Id.ToString()), part.Id, -quantity, "Списание",
                work.Id, null, checked(quantity * part.UnitPrice), op.Day));
        }
        Replace(f.Work, work with { Status = WorkStatus.Completed, Completed = op.Day,
            CompletionHours = f.Hours(machine), CompletionKm = f.Kilometers(machine), Cost = c.Cost, Notes = c.Notes }, x => x.Id);
        AddHistory(f, op, work.Id, "Выполнено", c.Notes);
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
                null, null, null, null, 0, ""));
        }
    }

    private static void SaveRepair(Fleet f, Repair r, DateOnly today)
    {
        var m = OpenMachine(f, r.MachineId);
        CheckEmployee(f, r.EmployeeId); Required(r.Description, "Описание неисправности", 500);
        Require(Enum.IsDefined(r.Status) && r.Opened <= today && r.Cost >= 0 &&
            (r.Status == RepairStatus.Closed ? r.Closed != null && r.Closed >= r.Opened && r.Closed <= today : r.Closed is null),
            "Проверьте даты и состояние ремонта.");
        var old = f.Repairs.Find(x => x.Id == r.Id);
        Require(old is null || old.MachineId == r.MachineId && old.Status != RepairStatus.Closed,
            "Закрытая заявка фиксируется в истории.");
        Replace(f.Repairs, r, x => x.Id);
        var active = f.Repairs.Any(x => x.MachineId == m.Id && x.Status != RepairStatus.Closed);
        Replace(f.Machines, m with { Status = active ? MachineStatus.Repair : MachineStatus.Ready }, x => x.Id);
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
