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
    }
}
