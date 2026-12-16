namespace AgroFleet.Maui;
public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly IServiceProvider services;
    public App(IServiceProvider services)
    {
        InitializeComponent();
        this.services = services;
        UserAppTheme = AppTheme.Light;
    }
    protected override Window CreateWindow(IActivationState? activationState) => new(services.GetRequiredService<AppShell>());
}
