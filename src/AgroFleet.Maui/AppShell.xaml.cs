using AgroFleet.Maui.ViewModels;
using AgroFleet.Maui.Views;

namespace AgroFleet.Maui;

public partial class AppShell : Shell
{
    public AppShell(Workspace vm)
    {
        InitializeComponent();
        Summary.Content = new DashboardPage(vm);
        Fleet.Content = new RecordsPage(vm, "Техника");
        Maintenance.Content = new RecordsPage(vm, "План ТО");
        Other.Content = new ModulesPage(vm);
#if MACCATALYST
        var navigation = (ControlTemplate)Resources["MacWorkspace"];
        foreach (var section in new[] { Summary, Fleet, Maintenance, Other })
            ((ContentPage)section.Content).ControlTemplate = navigation;
        SetTabBarIsVisible(this, false);
#endif
    }

    private async void OnWorkspaceNavigation(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string route })
            await GoToAsync(route, animate: false);
    }
}
