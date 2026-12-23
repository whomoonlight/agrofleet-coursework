using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using AgroFleet.Domain;

namespace AgroFleet.Application;

public sealed record FleetReport(string Name, string[] Columns, object?[][] Rows);

public static class Reports
{
    public static readonly string[] Names =
    [
        "Реестр сельскохозяйственной техники", "План технического обслуживания", "Просроченные обслуживания",
        "История эксплуатации", "История ремонтов", "Затраты на эксплуатацию", "Расход топлива",
        "Остатки запасных частей", "История складских операций", "Техническое состояние парка",
        "Простои по ремонтным заявкам", "Выполненные работы сотрудников"
    ];

    public static FleetReport Build(Fleet f, int kind, DateOnly first, DateOnly last, DateOnly today)
    {
        if (first > last) throw new RuleViolation("Начало периода должно предшествовать окончанию.");
        bool InPeriod(DateOnly day) => day >= first && day <= last;
        var machines = f.Machines.ToDictionary(x => x.Id);
        var parts = f.Parts.ToDictionary(x => x.Id);
        var people = f.Employees.ToDictionary(x => x.Id);
        string Machine(Guid id) => machines.GetValueOrDefault(id)?.Inventory ?? "—";
        string Person(Guid? id) => id is Guid key ? people.GetValueOrDefault(key)?.Name ?? "—" : "—";
        var usage = f.Usage.Where(x => InPeriod(DateOnly.FromDateTime(x.Start))).ToArray();
        var summary = Analytics.Calculate(f,today);
        string[] columns;
        IEnumerable<object?[]> rows;
        switch (kind)
        {
            case 0:
                columns = ["Инвентарный №","Категория","Модель","Год","Наработка, мч","Состояние"];
                rows = f.Machines.Where(x => x.Status != MachineStatus.Archived).OrderBy(x => x.Inventory)
                    .Select(x => new object?[] {x.Inventory,x.Category,x.Model,x.Year,f.Hours(x),Status(x.Status)});
                break;
            case 1:
            case 2:
                columns = ["Машина","Работа","Назначено","Порог, мч","Регламентная дата","Состояние"];
                rows = Analytics.WorkPlan(f,today).Where(x => x.Work.Status is WorkStatus.Scheduled or WorkStatus.InProgress)
                    .Where(x => kind == 1 || x.Plan?.Urgency == Urgency.Overdue)
                    .Where(x => x.Work.Assigned is not DateOnly day || InPeriod(day))
                    .Select(x => new object?[] {x.Machine,x.Work.Title,x.Work.Assigned,x.Plan?.HourLimit,x.Plan?.CalendarLimit,
                        x.Plan?.Urgency switch {Urgency.Overdue=>"Просрочено",Urgency.Due=>"Срок наступил",Urgency.Approaching=>"Срок близко",_=>"В плане"}});
                break;
            case 3:
                columns = ["Машина","Смена","Сотрудник","Наработка, мч","Пробег, км","Площадь, га","Топливо, л"];
                rows = usage.OrderBy(x => x.Start).Select(x => new object?[] {Machine(x.MachineId),x.Start.ToString("dd.MM.yyyy HH:mm"),
                    Person(x.EmployeeId),x.EndHours-x.StartHours,x.Kilometers,x.Area,x.FuelLiters});
                break;
            case 4:
                columns = ["Машина","Неисправность","Открыто","Закрыто","Исполнитель","Стоимость, руб."];
                rows = f.Repairs.Where(x => InPeriod(x.Opened)).Select(x => new object?[] {Machine(x.MachineId),
                    x.Description,x.Opened,x.Closed,Person(x.EmployeeId),x.Cost/100m});
                break;
            case 5:
                columns = ["Дата","Машина","Категория","Стоимость, руб."];
                rows = Analytics.CostEntries(f).Where(x => InPeriod(x.Day)).OrderBy(x => x.Day)
                    .Select(x => new object?[] {x.Day,x.Machine is Guid id ? Machine(id) : "—",x.Category,x.Kopecks/100m});
                break;
            case 6:
                columns = ["Машина","Заправлено, л","Стоимость ГСМ, руб.","Израсходовано, л","Наработка, мч","Л/мч"];
                var fuel = f.Expenses.Where(x => x.FuelLiters > 0 && InPeriod(x.Day)).ToLookup(x => x.MachineId);
                var shifts = usage.ToLookup(x => x.MachineId);
                rows = fuel.Select(x => x.Key).Union(shifts.Select(x => x.Key)).OrderBy(Machine).Select(id =>
                {
                    decimal consumed = shifts[id].Sum(x => x.FuelLiters);
                    decimal hours = shifts[id].Sum(x => x.EndHours - x.StartHours);
                    return new object?[] { Machine(id), fuel[id].Sum(x => x.FuelLiters), fuel[id].Sum(x => x.Amount) / 100m,
                        consumed, hours, Ratio(consumed, hours) };
                });
                break;
            case 7:
                columns = ["Код","Запчасть","Ед.","Остаток","Доступно","Минимум"];
                rows = f.Parts.OrderBy(x => x.Code).Select(x => new object?[] {x.Code,x.Name,x.Unit,f.Balance(x),f.Available(x),x.Minimum});
                break;
            case 8:
                columns = ["Дата","Запчасть","Операция","Изменение","Стоимость, руб."];
                rows = f.Stock.Where(x => InPeriod(x.Day)).Select(x => new object?[] {x.Day,parts.GetValueOrDefault(x.PartId)?.Name,x.Kind,x.Delta,x.Cost/100m});
                break;
            case 9:
                columns = ["Активных","Исправных","В ремонте","На ТО","Готовность, %"];
                rows = [new object?[] {summary.Total,summary.Ready,summary.Repair,summary.Service,summary.Readiness*100}];
                break;
            case 10:
                columns = ["Машина","Заявка","Начало в периоде","Конец в периоде","Часы","Оценка, руб."];
                rows = f.Repairs.Where(x=>x.Started.HasValue && x.Status!=RepairStatus.Cancelled &&
                    x.Started<=last && (x.Closed ?? today)>=first)
                    .Select(x=>
                    {
                        var started=x.Started!.Value;
                        var start = started < first ? first : started;
                        var end = (x.Closed ?? today) > last ? last : x.Closed ?? today;
                        decimal estimated = Math.Max(0,(end.DayNumber-start.DayNumber+1)*24m);
                        if (x.DowntimeHours is decimal time)
                            estimated=Math.Max(0,Math.Min(estimated,time-(start.DayNumber-started.DayNumber)*24m));
                        decimal? cost=f.Policy.DowntimeKopecksPerHour>0 ? estimated*f.Policy.DowntimeKopecksPerHour/100m : null;
                        return new object?[] {Machine(x.MachineId),x.Description,start,end,estimated,cost};
                    });
                break;
            case 11:
                columns = ["Сотрудник","Машина","Работа","Дата выполнения","Стоимость, руб."];
                rows = f.Work.Where(x => x.Status == WorkStatus.Completed && x.Completed is DateOnly day && InPeriod(day))
                    .Select(x => new object?[] {Person(x.EmployeeId),Machine(x.MachineId),x.Title,x.Completed,x.Cost/100m});
                break;
            default: throw new RuleViolation("Вид отчёта неизвестен.");
        }
        return new(Names[kind],columns,rows.ToArray());
    }

    private static decimal? Ratio(decimal quantity,decimal basis) => basis > 0 ? Math.Round(quantity/basis,2) : null;
    private static string Status(MachineStatus state) => state switch
    {
        MachineStatus.Ready => "Исправна", MachineStatus.Service => "На ТО", MachineStatus.Repair => "В ремонте", _ => "Архив"
    };

    public static void WriteCsv(TextWriter writer, FleetReport report)
    {
        static string Escape(object? value)
        {
            var text = value switch
            {
                DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? "",
                _ => value?.ToString() ?? ""
            };
            if (value is string && text.TrimStart() is ['=' or '+' or '-' or '@', ..]) text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        writer.WriteLine(string.Join(';', report.Columns.Select(Escape)));
        foreach (var row in report.Rows)
            writer.WriteLine(string.Join(';', row.Select(Escape)));
    }

    public static void WriteXlsx(Stream target, FleetReport report, string organization, DateOnly first, DateOnly last, DateOnly generated)
    {
        XNamespace sheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace docrel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace ct = "http://schemas.openxmlformats.org/package/2006/content-types";
        using var archive = new ZipArchive(target,ZipArchiveMode.Create,true);
        void Put(string name,XElement xml)
        {
            using var stream = archive.CreateEntry(name,CompressionLevel.Optimal).Open();
            new XDocument(xml).Save(stream);
        }
        XElement Relation(string type,string path) => new(rel+"Relationships",
            new XElement(rel+"Relationship",new XAttribute("Id","rId1"),new XAttribute("Type",docrel.NamespaceName+"/"+type),new XAttribute("Target",path)));
        Put("[Content_Types].xml",new(ct+"Types",
            new XElement(ct+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(ct+"Override",new XAttribute("PartName","/xl/workbook.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
            new XElement(ct+"Override",new XAttribute("PartName","/xl/worksheets/report.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"))));
        Put("_rels/.rels",Relation("officeDocument","xl/workbook.xml"));
        Put("xl/_rels/workbook.xml.rels",Relation("worksheet","worksheets/report.xml"));
        Put("xl/workbook.xml",new(sheetNs+"workbook",new XElement(sheetNs+"sheets",new XElement(sheetNs+"sheet",
            new XAttribute("name","Отчёт"),new XAttribute("sheetId",1),new XAttribute(docrel+"id","rId1")))));
        List<object?[]> values = [[organization],[report.Name],[$"Период с {first:dd.MM.yyyy} по {last:dd.MM.yyyy}"],
            [$"Дата формирования {generated:dd.MM.yyyy}"],report.Columns];
        values.AddRange(report.Rows);
        values.Add(["Количество строк",report.Rows.Length]);
        XElement Cell(object? value, string reference)
        {
            var cell = new XElement(sheetNs+"c",new XAttribute("r",reference));
            if (value is int or long or decimal)
            {
                cell.Add(new XElement(sheetNs+"v",Convert.ToString(value,CultureInfo.InvariantCulture)));
                return cell;
            }
            string text = value is DateOnly day ? day.ToString("dd.MM.yyyy") : value?.ToString() ?? "";
            var clean = new string(text.Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray());
            cell.Add(new XAttribute("t","inlineStr"),new XElement(sheetNs+"is",
                new XElement(sheetNs+"t", new XAttribute(XNamespace.Xml+"space","preserve"),clean)));
            return cell;
        }
        Put("xl/worksheets/report.xml",new(sheetNs+"worksheet",new XElement(sheetNs+"cols",
            new XElement(sheetNs+"col",new XAttribute("min",1),new XAttribute("max",report.Columns.Length),
                new XAttribute("width",24),new XAttribute("customWidth",1))),
            new XElement(sheetNs+"sheetData",values.Select((line,index) => new XElement(sheetNs+"row",new XAttribute("r",index+1),
                line.Select((cell,column)=>Cell(cell,$"{(char)('A'+column)}{index+1}")))))));
    }
}
