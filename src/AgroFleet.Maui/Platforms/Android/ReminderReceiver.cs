using Android.App;
using Android.Content;
using AgroFleet.Maui.Services;

namespace AgroFleet.Maui;

[BroadcastReceiver(Enabled=true, Exported=false)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced, Intent.ActionTimezoneChanged])]
public sealed class ReminderReceiver : BroadcastReceiver
{
    private const string Channel = "agrofleet-maintenance";
    private const string Reminder = "ru.agrofleet.coursework.DAILY_MAINTENANCE";
    private const int AlarmId = 2831;
    private const int NotificationId = 2832;

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null || !DeviceReminders.Enabled) return;
        if (intent.Action != Reminder)
        {
            Schedule(context,DeviceReminders.Hour);
            return;
        }
        var pending=GoAsync();
        if (pending is null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                if (!CanNotify(context)) return;
                var client=IPlatformApplication.Current?.Services.GetService<FleetClient>();
                if (client is null) return;
                var (due,coming)=await DeviceReminders.Summary(client);
                if (due+coming>0)
                    Post(context,"План технического обслуживания",$"Наступил срок: {due}. Скоро по регламенту: {coming}.");
            }
            catch (Exception e)
            {
                Android.Util.Log.Warn("AgroFleet", $"Локальное напоминание пропущено: {e.GetType().Name}");
            }
            finally { pending.Finish(); }
        });
    }

    private static PendingIntent Alarm(Context context) => PendingIntent.GetBroadcast(context,AlarmId,
        new Intent(context,typeof(ReminderReceiver)).SetAction(Reminder),
        PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    internal static void Schedule(Context context,int hour)
    {
        var alarms=(AlarmManager)context.GetSystemService(Context.AlarmService)!;
        var local=DateTime.Now;
        var next=local.Date.AddHours(hour);
        if (next<=local) next=next.AddDays(1);
        var due=new DateTimeOffset(next,TimeZoneInfo.Local.GetUtcOffset(next)).ToUnixTimeMilliseconds();
        alarms.SetInexactRepeating(AlarmType.RtcWakeup,due,AlarmManager.IntervalDay,Alarm(context));
    }

    internal static void Cancel(Context context)
    {
        var alarms=(AlarmManager)context.GetSystemService(Context.AlarmService)!;
        alarms.Cancel(Alarm(context));
    }

    internal static bool CanNotify(Context context)
    {
        var manager=(NotificationManager)context.GetSystemService(Context.NotificationService)!;
        return manager.AreNotificationsEnabled() && (!OperatingSystem.IsAndroidVersionAtLeast(26) ||
            manager.GetNotificationChannel(Channel)?.Importance != NotificationImportance.None);
    }

    internal static void Post(Context context,string title,string message)
    {
        var manager=(NotificationManager)context.GetSystemService(Context.NotificationService)!;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            manager.CreateNotificationChannel(new NotificationChannel(Channel,"Техническое обслуживание",NotificationImportance.Default));
        using var launch=new Intent(context,typeof(MainActivity));
        launch.AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        using var open=PendingIntent.GetActivity(context,NotificationId,launch,PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        using var builder=OperatingSystem.IsAndroidVersionAtLeast(26) ? new Notification.Builder(context,Channel) :
#pragma warning disable CS0618
            new Notification.Builder(context);
#pragma warning restore CS0618
        using var notification=builder.SetContentTitle(title).SetContentText(message)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo).SetAutoCancel(true)
            .SetVisibility(NotificationVisibility.Private).SetContentIntent(open).Build();
        manager.Notify(NotificationId,notification);
    }
}
