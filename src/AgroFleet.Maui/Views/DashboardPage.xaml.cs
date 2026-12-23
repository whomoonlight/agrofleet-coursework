using AgroFleet.Maui.ViewModels;
namespace AgroFleet.Maui.Views;
public partial class DashboardPage : ContentPage
{
    private readonly Dashboard model;
    public DashboardPage(Workspace vm)
    {
        InitializeComponent();
        BindingContext = model = new Dashboard(vm);
        Content.BindingContext = model;
    }
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await model.Appearing();
    }
}
