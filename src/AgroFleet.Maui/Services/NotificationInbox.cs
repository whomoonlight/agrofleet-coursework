using System.Text.Json;

namespace AgroFleet.Maui.Services;

public sealed record InboxEvent(DateTimeOffset Time,string Title,string Detail);

internal static class NotificationInbox
{
    internal static IReadOnlyList<InboxEvent> Read(string scope)
    {
        try { return JsonSerializer.Deserialize<InboxEvent[]>(Preferences.Default.Get(Key(scope),"[]")) ?? []; }
        catch (JsonException) { return []; }
    }

    internal static void Record(string scope,string title,string detail)
    {
        var events=new[] { new InboxEvent(DateTimeOffset.Now,title,detail) }.Concat(Read(scope)).Take(30);
        Preferences.Default.Set(Key(scope),JsonSerializer.Serialize(events));
    }

    private static string Key(string scope)=>"agro.inbox."+scope;
}
