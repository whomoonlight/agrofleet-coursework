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
        Content.BindingContext = model;
        if (title == "План ТО")
        {
            PageActions.Children.Add(MachinePassportPage.Action("Календарь", vm.OpenCalendar));
            PageActions.Children.Add(MachinePassportPage.Action("Регламенты", () => vm.OpenRecords("Регламенты")));
        }
        else if (title == "Склад")
            PageActions.Children.Add(MachinePassportPage.Action("История движения", () => vm.OpenRecords("Складские операции")));
        PageActions.IsVisible = PageActions.Children.Count > 0;
    }
    public void ApplyFilter(string filter)
    {
        if (model.Filters.Contains(filter)) model.Filter = filter;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await model.Appearing();
    }
}
