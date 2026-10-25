using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Views;

public partial class PlayerPage : ContentPage
{
    public PlayerPage(PlayerViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
