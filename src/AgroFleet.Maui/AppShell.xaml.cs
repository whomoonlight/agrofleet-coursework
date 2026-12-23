using AgroFleet.Maui.ViewModels;
using AgroFleet.Maui.Views;

namespace AgroFleet.Maui;

public partial class AppShell : Shell
{
    private readonly Workspace workspace;
#if MACCATALYST
    private readonly FleetRegistryPage registry;
#endif

    public AppShell(Workspace vm)
    {
        workspace = vm;
        InitializeComponent();
        Summary.Content = new DashboardPage(vm) { Title = "Обзор" };
        Maintenance.Content = new RecordsPage(vm, "План ТО") { Title = "План ТО" };
        Other.Content = new ModulesPage(vm) { Title = "Другие операции" };
#if MACCATALYST
        registry = new FleetRegistryPage(vm);
        Fleet.Content = registry;
        var template = (ControlTemplate)Resources["MacWorkspace"];
        foreach (var section in new[] { Summary, Fleet, Maintenance, Other })
            Configure((ContentPage)section.Content);

        AddSection("repairs", new RecordsPage(vm, "Ремонт") { Title = "Ремонт" });
        AddSection("stock", new RecordsPage(vm, "Склад") { Title = "Склад" });
        AddSection("fuel", new FuelPage(vm));
        AddSection("staff", new RecordsPage(vm, "Сотрудники") { Title = "Сотрудники" });
        AddSection("analytics", new AnalyticsPage(vm));
        AddSection("reports", new ReportsPage(vm));
        AddSection("settings", new SettingsPage(vm) { Title = "Настройки" });

        void Configure(ContentPage page)
        {
            page.ControlTemplate = template;
            SetNavBarIsVisible(page, false);
            SetTabBarIsVisible(page, false);
        }

        void AddSection(string route, ContentPage page)
        {
            Configure(page);
            var tab = new Tab { Route = $"{route}-tab", Title = page.Title };
            tab.Items.Add(new ShellContent { Route = route, Content = page, Title = page.Title });
            WorkspaceTabs.Items.Add(tab);
        }
#else
        Fleet.Content = new RecordsPage(vm, "Техника");
#endif
    }

    public async Task OpenSection(string route, string? filter = null)
    {
#if MACCATALYST
        var root = route is "dashboard" or "equipment" or "maintenance" or "modules" ? "" : $"{route}-tab/";
        await GoToAsync($"//workspace/{root}{route}", animate: false);
#else
        if (route is "dashboard" or "equipment" or "maintenance" or "modules")
            await GoToAsync($"//workspace/{route}", animate: false);
        else
        {
            string? section = route switch { "repairs" => "Ремонт", "stock" => "Склад", "fuel" => "ГСМ", _ => null };
            ContentPage page = route switch
            {
                "fuel" => new FuelPage(workspace),
                "reports" => new ReportsPage(workspace),
                _ when section is not null => new RecordsPage(workspace, section),
                _ => new AnalyticsPage(workspace)
            };
            SetNavBarIsVisible(page, true);
            await Navigation.PushAsync(page);
        }
#endif
        if (filter is null) return;
        if (CurrentPage is RecordsPage pageWithFilter) pageWithFilter.ApplyFilter(filter);
        if (CurrentPage is FleetRegistryPage fleet) fleet.ApplyStatus(filter);
    }

    private async void OnWorkspaceNavigation(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string route })
            await OpenSection(route);
    }

    private async void OnSearch(object? sender, EventArgs e)
    {
#if MACCATALYST
        if (sender is not SearchBar search || string.IsNullOrWhiteSpace(search.Text)) return;
        registry.Search(search.Text.Trim());
        await OpenSection("equipment");
#else
        await Task.CompletedTask;
#endif
    }

    private async void OnNotifications(object? sender, EventArgs e)
    {
        await workspace.Refresh();
        var page = new OperationsOverviewPage(workspace, false) { Title = "Уведомления" };
        SetNavBarIsVisible(page, true);
        await Navigation.PushAsync(page);
    }
}
