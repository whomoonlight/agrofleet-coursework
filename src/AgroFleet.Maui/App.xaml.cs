namespace AgroFleet.Maui;
public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly IServiceProvider services;
    public App(IServiceProvider services)
    {
        InitializeComponent();
        this.services = services;
        ApplyTheme();
    }
    internal void ApplyTheme() => UserAppTheme = Preferences.Default.Get("agro.theme",0) switch
    {
        1 => AppTheme.Dark,
        2 => AppTheme.Unspecified,
        _ => AppTheme.Light
    };
    protected override Window CreateWindow(IActivationState? activationState) => new(services.GetRequiredService<AppShell>());
}
