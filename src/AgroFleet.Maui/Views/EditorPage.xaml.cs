using AgroFleet.Maui.ViewModels;
namespace AgroFleet.Maui.Views;
public partial class EditorPage : ContentPage
{
    public EditorPage(Form model)
    {
        InitializeComponent();
        BindingContext = model;
    }
}
