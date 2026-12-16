using AgroFleet.Domain;

namespace AgroFleet.Application;

public static class MachineLocator
{
    private const string Prefix = "agrofleet:equipment:";

    public static string Payload(Guid id) => $"{Prefix}{id:D}";

    public static Machine ResolveQr(Fleet fleet, string text)
    {
        if (!text.StartsWith(Prefix,StringComparison.Ordinal) ||
            !Guid.TryParseExact(text.AsSpan(Prefix.Length),"D",out var id))
            throw new RuleViolation("Код не содержит идентификатор машины AgroFleet.");
        return fleet.Machines.Find(m=>m.Id==id)
            ?? throw new RuleViolation("Машина из QR-кода отсутствует в доступном парке.");
    }

    public static Machine ResolveTyped(Fleet fleet, string input)
    {
        var query = input.Trim();
        if (query.StartsWith(Prefix,StringComparison.Ordinal)) return ResolveQr(fleet,query);
        if (Guid.TryParse(query,out var id))
            return fleet.Machines.Find(m=>m.Id==id)
                ?? throw new RuleViolation("Машина с указанным идентификатором отсутствует в доступном парке.");
        return fleet.Machines.Find(m=>string.Equals(m.Inventory,query,StringComparison.OrdinalIgnoreCase))
            ?? throw new RuleViolation("Машина с указанным инвентарным номером не найдена.");
    }
}
