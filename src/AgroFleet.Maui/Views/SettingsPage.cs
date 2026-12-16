using AgroFleet.Maui.Services;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class SettingsPage : ContentPage
{
    public SettingsPage(Workspace vm)
    {
        Title="Настройки";
        var body=new VerticalStackLayout { Padding=20,Spacing=12 };
        body.Children.Add(new Label { Text=Title,FontSize=26,FontAttributes=FontAttributes.Bold });
        body.Children.Add(new Label { Text="Тема интерфейса",FontAttributes=FontAttributes.Bold });
        var themes=new Picker { Title="Тема",ItemsSource=new[] {"Светлая","Тёмная","Как в системе"} };
        themes.SelectedIndex=Preferences.Default.Get("agro.theme",0);
        themes.SelectedIndexChanged+=(_,_)=>
        {
            if (themes.SelectedIndex<0) return;
            Preferences.Default.Set("agro.theme",themes.SelectedIndex);
            if (Microsoft.Maui.Controls.Application.Current is App app) app.ApplyTheme();
        };
        body.Children.Add(themes);
        body.Children.Add(new Label { Text="Синхронизация",FontAttributes=FontAttributes.Bold });
        body.Children.Add(new Label { Text=vm.ConnectionStatus });
        if (vm.CanManage) body.Children.Add(MachinePassportPage.Action("Параметры планирования",vm.ConfigurePlanner));
        if (DeviceReminders.Supported)
        {
            body.Children.Add(new Label { Text="Напоминания Android",FontAttributes=FontAttributes.Bold });
            var status=new Label { Text=ReminderStatus() };
            body.Children.Add(status);
            body.Children.Add(MachinePassportPage.Action("Включить и выбрать час",async ()=>
            {
                var entered=await Shell.Current.DisplayPromptAsync("Час напоминания","Введите число от 0 до 23","Включить","Отмена",
                    initialValue:DeviceReminders.Hour.ToString(),keyboard:Keyboard.Numeric);
                if (entered is null) return;
                if (!int.TryParse(entered,out var hour)) throw new AgroFleet.Domain.RuleViolation("Введите целый час от 0 до 23.");
                await DeviceReminders.Enable(hour);
                status.Text=ReminderStatus();
            }));
            body.Children.Add(MachinePassportPage.Action("Отправить пробное",()=>
            {
                DeviceReminders.Preview();
                return Task.CompletedTask;
            }));
            body.Children.Add(MachinePassportPage.Action("Выключить напоминания",()=>
            {
                DeviceReminders.Disable();
                status.Text=ReminderStatus();
                return Task.CompletedTask;
            }));
        }
        body.Children.Add(new Label { Text="AgroFleet 0.2.0. Учёт сельскохозяйственной техники и планирование обслуживания." });
        Content=new ScrollView { Content=body };
    }

    private static string ReminderStatus() => DeviceReminders.Enabled
        ? $"Включены. Ориентировочное время {DeviceReminders.Hour:D2}:00 по местному времени."
        : "Выключены.";
}
