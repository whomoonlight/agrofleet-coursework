using AgroFleet.Maui.Services;
using AgroFleet.Maui.ViewModels;
using AgroFleet.Maui.Views;
using CommunityToolkit.Maui;

namespace AgroFleet.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder().UseMauiApp<App>().UseMauiCommunityToolkit();
        builder.Services.AddSingleton<FleetClient>();
        builder.Services.AddSingleton<Workspace>();
        builder.Services.AddSingleton<AppShell>();
        return builder.Build();
    }
}
