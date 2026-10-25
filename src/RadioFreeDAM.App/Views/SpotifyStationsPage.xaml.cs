using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Views;

public partial class SpotifyStationsPage : ContentPage
{
    private readonly SpotifyStationsViewModel _vm;

    public SpotifyStationsPage(SpotifyStationsViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (_vm.LoadCommand.CanExecute(null)) _vm.LoadCommand.Execute(null);
    }
}
