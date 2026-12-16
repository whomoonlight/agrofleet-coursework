using System.Text.Json;
using System.Text.Json.Nodes;
using AgroFleet.Contracts;
using AgroFleet.Domain;

namespace AgroFleet.Application;

public static class FleetChanges
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static JsonElement Snapshot(Fleet f) => JsonSerializer.SerializeToElement(f,Json);

    public static FleetDelta Build(JsonElement before,Fleet current)
    {
        var tables=new Dictionary<string,RowChange[]>(StringComparer.Ordinal);
        var after=Snapshot(current);
        foreach (var table in after.EnumerateObject().Where(p=>p.Value.ValueKind==JsonValueKind.Array))
        {
            var previous=before.GetProperty(table.Name).EnumerateArray().ToDictionary(RowId);
            var modified=new List<RowChange>();
            foreach (var row in table.Value.EnumerateArray())
            {
                var id=RowId(row);
                if (!previous.Remove(id,out var old) || !JsonElement.DeepEquals(row,old))
                    modified.Add(new(id,row));
            }
            modified.AddRange(previous.Keys.Select(id=>new RowChange(id,null)));
            if (modified.Count>0) tables.Add(table.Name,modified.ToArray());
        }
        return new(before.GetProperty("revision").GetInt64(),current.Revision,tables);
    }

    public static FleetDelta Merge(long start,IReadOnlyList<FleetDelta> history)
    {
        long version=start;
        var tables=new Dictionary<string,Dictionary<Guid,RowChange>>(StringComparer.Ordinal);
        foreach (var delta in history)
        {
            if (delta.From!=version || delta.Through!=version+1)
                throw new RuleViolation("В истории версий отсутствуют изменения.");
            foreach (var (table,changes) in delta.Tables)
            {
                if (!tables.TryGetValue(table,out var entries)) tables.Add(table,entries=[]);
                foreach (var row in changes) entries[row.Id]=row;
            }
            version=delta.Through;
        }
        return new(start,version,tables.ToDictionary(p=>p.Key,p=>p.Value.Values.ToArray()));
    }

    public static Fleet Apply(Fleet local,FleetDelta delta)
    {
        if (local.Revision!=delta.From || delta.Through<=delta.From)
            throw new ConflictException(local.Revision);
        JsonObject snapshot=JsonSerializer.SerializeToNode(local,Json)!.AsObject();
        foreach (var (name,changes) in delta.Tables)
        {
            if (snapshot[name] is not JsonArray existing) throw new RuleViolation("Несовместимая версия данных.");
            var rows=existing.ToDictionary(x=>x!["id"]!.GetValue<Guid>(),x=>x);
            foreach (var row in changes)
            {
                if (row.Row is JsonElement value)
                {
                    if (RowId(value)!=row.Id) throw new RuleViolation("Ключ записи не соответствует изменению.");
                    rows[row.Id]=JsonNode.Parse(value.GetRawText());
                }
                else rows.Remove(row.Id);
            }
            snapshot[name]=new JsonArray(rows.Values.Select(x=>x?.DeepClone()).ToArray());
        }
        snapshot["revision"]=delta.Through;
        return snapshot.Deserialize<Fleet>(Json) ?? throw new RuleViolation("Сервер не вернул данные.");
    }

    private static Guid RowId(JsonElement row) => row.GetProperty("id").GetGuid();
}
