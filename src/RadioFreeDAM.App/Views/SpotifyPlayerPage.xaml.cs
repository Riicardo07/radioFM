using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Views;

public partial class SpotifyPlayerPage : ContentPage
{
    private readonly SpotifyPlayerViewModel _vm;

    public SpotifyPlayerPage(SpotifyPlayerViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Leave(); // para la música al salir
    }
}
