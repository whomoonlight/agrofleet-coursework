using AgroFleet.Domain;

namespace AgroFleet.Application;

public static class Checklist
{
    public static string[] Parse(string? contents) => (contents ?? "")
        .Split([';', '\n'],StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal).ToArray();

    public static string[] Required(Fleet state,Work work) =>
        Parse(work.ChecklistSnapshot ?? state.Rules.Find(rule=>rule.Id==work.RuleId)?.Checklist);
}
