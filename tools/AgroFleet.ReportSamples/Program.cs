using AgroFleet.Application;

if (args.Length != 1)
{
    Console.Error.WriteLine("Укажите выходную папку.");
    return 2;
}

var today = new DateOnly(2026,12,16);
var first = today.AddMonths(-6);
var f = FleetDemo.Create(today);
Directory.CreateDirectory(args[0]);
for (int i=0;i<Reports.Names.Length;i++)
{
    var report = Reports.Build(f,i,first,today,today);
    using var stream = File.Create(Path.Combine(args[0],$"{i+1:D2} {report.Name}.xlsx"));
    Reports.WriteXlsx(stream,report,"Учебное хозяйство AgroFleet",first,today,today);
}

File.WriteAllText(Path.Combine(args[0],"Шаблон_импорта.csv"),PortableData.CsvTemplate);
Console.WriteLine($"Записано {Reports.Names.Length} XLSX и шаблон CSV.");
return 0;
