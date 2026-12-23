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
        string[] positions = ["Механизатор", "Механик", "Механизатор", "Инженер", "Ответственный за склад"];
        for (int i = 0; i < 20; i++)
            f.Employees.Add(new(Id(2, i), $"Учебный сотрудник {i + 1:00}", positions[i % positions.Length],
                Id(1, i % 5), ""));
        (string Category, string Manufacturer, string Model)[] types =
        [
            ("Трактор", "МТЗ", "Беларус 1221"),
            ("Трактор", "Петербургский тракторный завод", "Кировец К-742"),
            ("Зерноуборочный комбайн", "Ростсельмаш", "ACROS 595"),
            ("Кормоуборочный комбайн", "CLAAS", "JAGUAR 850"),
            ("Трактор", "John Deere", "6155M"),
            ("Посевная техника", "Amazone", "Cirrus 6003"),
            ("Почвообрабатывающая техника", "Horsch", "Joker 6 RT"),
            ("Опрыскиватель", "Amazone", "UX 4201"),
            ("Транспорт", "КАМАЗ", "43118"),
            ("Прочая техника", "Manitou", "MLT 737")
        ];
        for (int i = 0; i < 4; i++) f.Suppliers.Add(new(Id(5, i), $"Учебный поставщик {i + 1}", ""));
        for (int i = 0; i < 70; i++)
            f.Parts.Add(new(Id(6, i), $"Ч-{i + 1:0000}", $"{(i % 2 == 0 ? "Фильтр" : "Комплект крепежа")} учебный {i + 1}",
                "шт.", i % 13, 3, 10_000 + i * 1200, Id(5, i % 4)));
        var rule = new Rule(Id(4, 0), "ТО-1 (учебный регламент)", "", "", 250, null, 180, null, null,
            "Осмотр; Проверка жидкостей; Замена фильтров", 440000, "Учебный интервал, не норма производителя");
        f.Rules.Add(rule);
        for (int i = 0; i < 40; i++)
        {
            var type = types[i % types.Length];
            var machine = new Machine(Id(3, i), $"АФ-{i + 1:000}", type.Category, type.Manufacturer, type.Model, 2016 + i % 8, 1200 + i * 23, 0, old,
                i % 11 == 0 ? MachineStatus.Repair : MachineStatus.Ready, Id(1, i % 5), Id(2, i % 20),
                $"DEMO-{i:000}", "", "Учебная база", "Демонстрационная техника");
            f.Machines.Add(machine);
            var hours = machine.InitialHours;
            for (int month = 6; month >= 0; month--)
            {
                var day = today.AddMonths(-month).AddDays(-(i % 3));
                var end = day.ToDateTime(new TimeOnly(12, 0));
                var worked = 28 + i % 30;
                var start = end.AddHours(-worked - 12);
                f.Usage.Add(new(Id(7 + i, month), machine.Id, Id(2, i % 20), start, end, hours, hours + worked,
                    0, 4 + i % 16, 20 + i % 50, "Учебная наработка за период"));
                hours += worked;
                f.Expenses.Add(new(Id(50 + i, month), machine.Id, day, "Топливо (учебное)", (20 + i % 50) * 6300,
                    20 + i % 50, "Дизельное топливо", 6300, hours, machine.EmployeeId));
            }
            if (i % 3 == 0)
            {
                var day = today.AddMonths(-4);
                var workId = Id(96, i);
                var part = f.Parts[i];
                f.Work.Add(new(workId, machine.Id, rule.Id, machine.EmployeeId, rule.Name, WorkStatus.Completed,
                    day, day, machine.InitialHours + 3 * (28 + i % 30), 0, 440000, "Учебная запись"));
                f.Stock.Add(new(Id(106, i), part.Id, 3, "Учебный приход", null, null, 3 * part.UnitPrice, day.AddDays(-3)));
                f.Stock.Add(new(Id(107, i), part.Id, -1, "ТО: замена фильтра", workId, null, part.UnitPrice, day));
            }
            f.Work.Add(new(Id(95, i), machine.Id, rule.Id, machine.EmployeeId, rule.Name, WorkStatus.Scheduled,
                null, null, null, null, 0, ""));
            if (i % 11 == 0)
                f.Repairs.Add(new(Id(97, i), machine.Id, machine.EmployeeId, "Учебная заявка: проверка гидравлики",
                    today.AddDays(-8 - i % 5), null, i % 2 == 0 ? RepairStatus.Open : RepairStatus.InProgress, 0,
                    Started: i % 2 == 0 ? null : today.AddDays(-4)));
            else if (i % 10 == 0)
                f.Repairs.Add(new(Id(97, i), machine.Id, machine.EmployeeId, "Учебная заявка: замена соединения",
                    today.AddDays(-25), today.AddDays(-22), RepairStatus.Closed, 230000,
                    Started: today.AddDays(-24), Result: "Учебный ремонт завершён", DowntimeHours: 16));
        }
        return f;
    }

    private static Guid Id(int group, int index) => new(group, 0, 0, 0, 0, 0, 0, 0, 0, (byte)(index / 256), (byte)index);
}
