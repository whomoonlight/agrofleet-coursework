using AgroFleet.Application;

namespace AgroFleet.Maui.Services;

internal static class DeviceReminders
{
    internal static bool Supported => DeviceInfo.Platform==DevicePlatform.Android;
    internal static bool Enabled => Preferences.Default.Get("agro.reminders",false);
    internal static int Hour => Preferences.Default.Get("agro.reminder-hour",8);

    internal static async Task Enable(int hour)
    {
        if (hour is < 0 or > 23) throw new AgroFleet.Domain.RuleViolation("Укажите час от 0 до 23.");
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
            await Permissions.RequestAsync<Permissions.PostNotifications>() != PermissionStatus.Granted)
            throw new AgroFleet.Domain.RuleViolation("Разрешите уведомления AgroFleet в настройках Android.");
        var context = Android.App.Application.Context;
        if (!ReminderReceiver.CanNotify(context))
            throw new AgroFleet.Domain.RuleViolation("Уведомления AgroFleet отключены в настройках Android.");
        Preferences.Default.Set("agro.reminder-hour",hour);
        Preferences.Default.Set("agro.reminders",true);
        ReminderReceiver.Schedule(context,hour);
#else
        await Task.CompletedTask;
        throw new AgroFleet.Domain.RuleViolation("Системные напоминания доступны на Android.");
#endif
    }

    internal static void Disable()
    {
        Preferences.Default.Set("agro.reminders",false);
#if ANDROID
        ReminderReceiver.Cancel(Android.App.Application.Context);
#endif
    }

    internal static void Preview()
    {
#if ANDROID
        var context=Android.App.Application.Context;
        if (!Enabled || !ReminderReceiver.CanNotify(context))
            throw new AgroFleet.Domain.RuleViolation("Сначала включите уведомления.");
        ReminderReceiver.Post(context,"Уведомления AgroFleet","Напоминания об обслуживании включены.");
#endif
    }

    internal static async Task<(int Due,int Coming)> Summary(FleetClient client)
    {
        var f=await client.Load();
        var summary=Analytics.Calculate(f,client.Today);
        return (summary.Overdue,summary.Upcoming);
    }
}
