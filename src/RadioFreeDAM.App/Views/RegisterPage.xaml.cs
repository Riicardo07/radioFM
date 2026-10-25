using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Views;

public partial class RegisterPage : ContentPage
{
    public RegisterPage(RegisterViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
