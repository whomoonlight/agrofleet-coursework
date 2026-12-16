using AgroFleet.Maui.ViewModels;
namespace AgroFleet.Maui.Views;
public partial class RecordsPage : ContentPage
{
    private readonly Records model;
    public RecordsPage(Workspace vm, string title)
    {
        InitializeComponent();
        Title = title;
        BindingContext = model = new Records(vm,title);
    }
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await model.Appearing();
    }
}
