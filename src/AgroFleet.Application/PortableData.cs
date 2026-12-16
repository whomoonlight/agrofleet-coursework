using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroFleet.Domain;
using Microsoft.VisualBasic.FileIO;

namespace AgroFleet.Application;

public sealed record BackupEnvelope(int Format, DateTimeOffset Created, string Digest, byte[] Payload);
public sealed record ImportPreview(List<Machine> Machines, List<string> Errors);

public static class PortableData
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const int Limit = 28 * 1024 * 1024;
    public const string CsvTemplate = "inventory;category;manufacturer;model;year;hours;km;commissioned\nAF-101;Трактор;Учебная марка;Модель А;2025;420.5;0;2025-03-01\n";

    public static BackupEnvelope MakeBackup(Fleet f)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(f,Json);
        if (bytes.Length > Limit) throw new RuleViolation("Учебная база превышает размер переносимой копии.");
        return new(1,DateTimeOffset.UtcNow,Convert.ToHexString(SHA256.HashData(bytes)),bytes);
    }

    public static Fleet OpenBackup(BackupEnvelope backup)
    {
        if (backup.Format != 1 || backup.Payload is null || backup.Payload.Length > Limit ||
            !string.Equals(backup.Digest,Convert.ToHexString(SHA256.HashData(backup.Payload)),StringComparison.OrdinalIgnoreCase))
            throw new RuleViolation("Копия повреждена или её версия не поддерживается.");
        var state=JsonSerializer.Deserialize<Fleet>(backup.Payload,Json) ?? throw new RuleViolation("В копии нет данных.");
        var files=state.Attachments.ToArray();
        state.Attachments.Clear();
        foreach (var file in files) state.Attachments.Add(AttachmentFiles.Validate(file,state,file.Added));
        return state;
    }

    public static IReadOnlyList<string> MachineColumns { get; } =
        Array.AsReadOnly(new[] { "inventory","category","manufacturer","model","year","hours","km","commissioned" });

    public static string[] CsvHeader(string csv)
    {
        try
        {
            using var parser=CsvParser(csv);
            return (parser.ReadFields() ?? []).Select(x=>x.Trim('\uFEFF').Trim()).ToArray();
        }
        catch (MalformedLineException)
        {
            throw new RuleViolation("Некорректный заголовок CSV.");
        }
    }

    private static TextFieldParser CsvParser(string csv)
    {
        var parser=new TextFieldParser(new StringReader(csv));
        var heading=csv.Split('\n',2)[0];
        parser.SetDelimiters(heading.Contains(';') ? ";" : heading.Contains('\t') ? "\t" : ",");
        parser.HasFieldsEnclosedInQuotes=true;
        return parser;
    }

    public static ImportPreview ReadMachines(string csv,Fleet state,DateOnly today,
        IReadOnlyDictionary<string,string>? mapping=null)
    {
        var rows = new List<Machine>();
        var errors = new List<string>();
        var used = state.Machines.Select(x=>x.Inventory).ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var parser=CsvParser(csv);
        try
        {
            var header = (parser.ReadFields() ?? []).Select(x=>x.Trim('\uFEFF').Trim()).ToArray();
            if (header.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=header.Length)
                return new(rows,["В заголовке CSV повторяются названия колонок."]);
            var columns = MachineColumns.Select(key=>Array.FindIndex(header,c=>string.Equals(c,mapping?.GetValueOrDefault(key) ?? key,
                StringComparison.OrdinalIgnoreCase))).ToArray();
            if (columns.Contains(-1) || columns.Distinct().Count()!=columns.Length)
                return new(rows,["Сопоставьте каждое поле отдельной колонке CSV."]);
            for (int line=2; !parser.EndOfData; line++)
            {
                if (line > 101) { errors.Add("В одном файле разрешено до 100 машин."); break; }
                var cells = parser.ReadFields() ?? [];
                if (columns.Any(i=>i >= cells.Length)) { errors.Add($"Строка {line}. Не хватает значений."); continue; }
                var data = columns.Select(i=>cells[i].Trim()).ToArray();
                var inventory = data[0].ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(inventory) || used.Contains(inventory))
                { errors.Add($"Строка {line}. Пустой или повторный инвентарный номер {inventory}."); continue; }
                if (!int.TryParse(data[4],out int year) ||
                    !decimal.TryParse(data[5].Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out decimal hours) ||
                    !decimal.TryParse(data[6].Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out decimal km) ||
                    !DateOnly.TryParseExact(data[7],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date) ||
                    date > today || year < 1900 || year > today.Year + 1 || inventory.Length > 40 ||
                    data.Skip(1).Take(3).Any(x=>x.Length is 0 or >100))
                { errors.Add($"Строка {line}. Проверьте поля, дату, год и показания."); continue; }
                used.Add(inventory);
                rows.Add(new(Guid.NewGuid(),inventory,data[1],data[2],data[3],year,hours,km,date,
                    MachineStatus.Ready,null,null,"","","","Импорт CSV"));
            }
        }
        catch (MalformedLineException e) { errors.Add($"Некорректный CSV около строки {e.LineNumber}."); }
        return new(rows,errors);
    }

    public static async Task<string> ReadText(Stream stream, int limit)
    {
        var buffer = new byte[8192];
        using var content = new MemoryStream();
        int n;
        while ((n = await stream.ReadAsync(buffer)) > 0)
        {
            if (content.Length + n > limit) throw new RuleViolation("Файл превышает допустимый размер.");
            content.Write(buffer,0,n);
        }
        content.Position = 0;
        using var reader = new StreamReader(content,new UTF8Encoding(false,true));
        return await reader.ReadToEndAsync();
    }
}
