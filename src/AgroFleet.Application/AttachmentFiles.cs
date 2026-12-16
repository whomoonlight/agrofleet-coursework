using AgroFleet.Domain;

namespace AgroFleet.Application;

public static class AttachmentFiles
{
    public const int FileLimit = 2 * 1024 * 1024;
    public const int FleetLimit = 16 * 1024 * 1024;

    public static string MimeType(ReadOnlySpan<byte> content)
    {
        if (content.Length is < 9 or > FileLimit)
            throw new RuleViolation("Размер файла должен быть от 9 байт до 2 МБ.");
        int trailer = content.LastIndexOf("%%EOF"u8);
        if (content.StartsWith("%PDF-"u8) && trailer >= Math.Max(0,content.Length - 1024))
            return "application/pdf";
        if (content.StartsWith<byte>([137,80,78,71,13,10,26,10]))
            return "image/png";
        if (content.StartsWith<byte>([255,216,255]) && content.EndsWith<byte>([255,217]))
            return "image/jpeg";
        throw new RuleViolation("Допускаются файлы PDF, JPEG и PNG.");
    }

    public static string Extension(string mime) => mime switch
    {
        "application/pdf" => ".pdf",
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        _ => throw new RuleViolation("Формат файла не поддерживается.")
    };

    public static async Task<byte[]> Read(Stream source, int limit = FileLimit)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        int n;
        while ((n = await source.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + n > limit) throw new RuleViolation("Файл превышает допустимый размер.");
            buffer.Write(chunk,0,n);
        }

        return buffer.ToArray();
    }

    public static Attachment Validate(Attachment a, Fleet state, DateOnly today)
    {
        if (a.Id == Guid.Empty || a.MachineId == Guid.Empty ||
            a.Name is null || a.Name.Trim().Length is < 1 or > 120 || a.Name.Any(c=>char.IsControl(c) || c is '/' or '\\') ||
            a.Content is null || a.WorkId is not null && a.RepairId is not null)
            throw new RuleViolation("Некорректное вложение.");
        if (!state.Machines.Any(m => m.Id == a.MachineId) ||
            a.WorkId is Guid w && !state.Work.Any(x => x.Id == w && x.MachineId == a.MachineId) ||
            a.RepairId is Guid r && !state.Repairs.Any(x => x.Id == r && x.MachineId == a.MachineId))
            throw new RuleViolation("Машина, работа ТО или заявка для вложения не найдена.");
        if (state.Attachments.Any(x=>x.Id==a.Id) || state.Attachments.Sum(x=>(long)x.Content.Length) + a.Content.Length > FleetLimit)
            throw new RuleViolation("Файл уже учтён или достигнут общий лимит вложений 16 МБ.");
        string mime = MimeType(a.Content);
        if (!string.Equals(a.MimeType,mime,StringComparison.Ordinal))
            throw new RuleViolation("Содержимое файла не соответствует указанному формату.");
        return a with { Name = a.Name.Trim(), Added = today };
    }
}
