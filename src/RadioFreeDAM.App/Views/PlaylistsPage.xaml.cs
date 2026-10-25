using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Views;

public partial class PlaylistsPage : ContentPage
{
    private readonly PlaylistsViewModel _vm;

    public PlaylistsPage(PlaylistsViewModel vm)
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
