using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioFreeDAM.App.Models;

/// <summary>Chip de género en Inicio: el género y si está seleccionado.</summary>
public partial class GenreChip(Genre genre) : ObservableObject
{
    public Genre Genre { get; } = genre;
    public string Name => Genre.Name;

    [ObservableProperty]
    private bool isSelected;
}
