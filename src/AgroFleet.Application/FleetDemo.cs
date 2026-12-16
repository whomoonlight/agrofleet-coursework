using AgroFleet.Domain;

namespace AgroFleet.Application;

public static class FleetDemo
{
    public static Fleet Create(DateOnly today)
    {
        var f = new Fleet();
        var old = today.AddMonths(-7);
        string[] labels = ["Полевая бригада", "Ремонтная база", "Транспорт", "Склад", "Семенной участок"];
        for (int i = 0; i < labels.Length; i++) f.Departments.Add(new(Id(1, i), labels[i]));
        for (int i = 0; i < 20; i++)
            f.Employees.Add(new(Id(2, i), $"Учебный сотрудник {i + 1:00}", i % 2 == 0 ? "Механизатор" : "Механик", Id(1, i % 5), ""));
        string[] makers = ["МТЗ", "Петербургский тракторный завод", "Ростсельмаш", "CLAAS", "John Deere"];
        string[] models = ["Беларус 1221", "Кировец К-742", "ACROS 595", "LEXION 670", "6155M"];
        for (int i = 0; i < 4; i++) f.Suppliers.Add(new(Id(5, i), $"Учебный поставщик {i + 1}", ""));
        for (int i = 0; i < 70; i++)
            f.Parts.Add(new(Id(6, i), $"Ч-{i + 1:0000}", $"{(i % 2 == 0 ? "Фильтр" : "Комплект крепежа")} учебный {i + 1}",
                "шт.", i % 13, 3, 10_000 + i * 1200, Id(5, i % 4)));
        var rule = new Rule(Id(4, 0), "ТО-1 (учебный регламент)", "", "", 250, null, 180, null, null,
            "Осмотр; Проверка жидкостей; Замена фильтров", 440000, "Учебный интервал, не норма производителя");
        f.Rules.Add(rule);
        for (int i = 0; i < 40; i++)
        {
            var machine = new Machine(Id(3, i), $"АФ-{i + 1:000}", i % 5 is 2 or 3 ? "Комбайн" : "Трактор",
                makers[i % 5], models[i % 5], 2016 + i % 8, 1200 + i * 23, 0, old,
                i % 11 == 0 ? MachineStatus.Repair : MachineStatus.Ready, Id(1, i % 5), Id(2, i % 20),
                $"DEMO-{i:000}", "", "Учебная база", "Демонстрационная техника");
            f.Machines.Add(machine);
            var hours = machine.InitialHours;
            for (int month = 6; month >= 0; month--)
            {
                var day = today.AddMonths(-month).AddDays(-(i % 3));
                var start = day.ToDateTime(new TimeOnly(8, 0));
                var end = day.ToDateTime(new TimeOnly(12, 0));
                var worked = 28 + i % 30;
                f.Usage.Add(new(Id(7 + i, month), machine.Id, Id(2, i % 20), start, end, hours, hours + worked,
                    0, 4 + i % 16, 20 + i % 50, "Учебная наработка за период"));
                hours += worked;
                f.Expenses.Add(new(Id(50 + i, month), machine.Id, day, "Топливо (учебное)", (20 + i % 50) * 6300, 20 + i % 50));
            }
            if (i % 3 == 0)
                f.Work.Add(new(Id(96, i), machine.Id, rule.Id, machine.EmployeeId, rule.Name, WorkStatus.Completed,
                    today.AddMonths(-4), today.AddMonths(-4), machine.InitialHours + 3 * (28 + i % 30), 0, 440000, "Учебная запись"));
            f.Work.Add(new(Id(95, i), machine.Id, rule.Id, machine.EmployeeId, rule.Name, WorkStatus.Scheduled,
                null, null, null, null, 0, ""));
            if (i % 11 == 0)
                f.Repairs.Add(new(Id(97, i), machine.Id, machine.EmployeeId, "Учебная заявка: проверка гидравлики",
                    today.AddDays(-i % 5), null, i % 2 == 0 ? RepairStatus.Open : RepairStatus.InProgress, 0));
            else if (i % 10 == 0)
                f.Repairs.Add(new(Id(97, i), machine.Id, machine.EmployeeId, "Учебная заявка: замена соединения",
                    today.AddDays(-25), today.AddDays(-22), RepairStatus.Closed, 230000));
        }
        return f;
    }

    private static Guid Id(int group, int index) => new(group, 0, 0, 0, 0, 0, 0, 0, 0, (byte)(index / 256), (byte)index);
}
