using System.Windows.Input;
using Microsoft.Maui.Controls.Shapes;

namespace RadioFreeDAM.App.Controls;

/// <summary>
/// Botón redondo con un icono vectorial. Área táctil mínima de 44×44 y pequeña animación al pulsar.
/// Uso: &lt;c:IconButton Glyph="{x:Static c:Icons.Play}" Diameter="64" Fill="{StaticResource PrimaryBrush}" Command="{Binding PlayCommand}" /&gt;
/// </summary>
public class IconButton : ContentView
{
    public static readonly BindableProperty GlyphProperty =
        BindableProperty.Create(nameof(Glyph), typeof(string), typeof(IconButton), null, propertyChanged: OnVisualChanged);

    public static readonly BindableProperty IconColorProperty =
        BindableProperty.Create(nameof(IconColor), typeof(Color), typeof(IconButton), Colors.White, propertyChanged: OnVisualChanged);

    public static readonly BindableProperty IconSizeProperty =
        BindableProperty.Create(nameof(IconSize), typeof(double), typeof(IconButton), 22d, propertyChanged: OnVisualChanged);

    public static readonly BindableProperty DiameterProperty =
        BindableProperty.Create(nameof(Diameter), typeof(double), typeof(IconButton), 44d, propertyChanged: OnVisualChanged);

    public static readonly BindableProperty FillProperty =
        BindableProperty.Create(nameof(Fill), typeof(Brush), typeof(IconButton), null, propertyChanged: OnVisualChanged);

    public static readonly BindableProperty CommandProperty =
        BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(IconButton));

    public static readonly BindableProperty CommandParameterProperty =
        BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(IconButton));

    private readonly IconView _icon = new();
    private readonly Border _circle = new()
    {
        StrokeThickness = 0,
        StrokeShape = new Ellipse(),
        Padding = 0,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center
    };

#if WINDOWS
    // En Windows un toque dentro de una fila que ya tiene su propio TapGestureRecognizer
    // (por ejemplo el corazón de una emisora) no llegaba a este control. Un botón nativo
    // transparente por encima recibe siempre el clic y no deja que la fila lo capture.
    private readonly Button _hit = new()
    {
        BackgroundColor = Colors.Transparent,
        BorderWidth = 0,
        Padding = 0,
        Text = string.Empty,
        MinimumWidthRequest = 0,
        MinimumHeightRequest = 0
    };
#endif

    public IconButton()
    {
        _circle.Content = _icon;
#if WINDOWS
        _circle.InputTransparent = true;
        _hit.Clicked += (_, _) => OnTapped(this, null);
        var layer = new Grid();
        layer.Add(_circle);
        layer.Add(_hit);
        Content = layer;
#else
        Content = _circle;

        var tap = new TapGestureRecognizer();
        tap.Tapped += OnTapped;
        GestureRecognizers.Add(tap);
#endif

        SemanticProperties.SetHint(this, "Botón");
        UpdateVisual();
    }

    public string? Glyph { get => (string?)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public Color IconColor { get => (Color)GetValue(IconColorProperty); set => SetValue(IconColorProperty, value); }
    public double IconSize { get => (double)GetValue(IconSizeProperty); set => SetValue(IconSizeProperty, value); }
    public double Diameter { get => (double)GetValue(DiameterProperty); set => SetValue(DiameterProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }

    private static void OnVisualChanged(BindableObject b, object o, object n) => ((IconButton)b).UpdateVisual();

    private void UpdateVisual()
    {
        _icon.Glyph = Glyph;
        _icon.IconColor = IconColor;
        _icon.IconSize = IconSize;

        var d = Math.Max(Diameter, 32);
        _circle.WidthRequest = d;
        _circle.HeightRequest = d;
        _circle.Background = Fill ?? new SolidColorBrush(Colors.Transparent);

        // Área táctil cómoda aunque el círculo sea pequeño.
        WidthRequest = Math.Max(d, 44);
        HeightRequest = Math.Max(d, 44);
#if WINDOWS
        _hit.WidthRequest = WidthRequest;
        _hit.HeightRequest = HeightRequest;
        _hit.CornerRadius = (int)(WidthRequest / 2);
#endif
    }

    private async void OnTapped(object? sender, TappedEventArgs? e)
    {
        if (!IsEnabled) return;
        if (Command?.CanExecute(CommandParameter) == true)
            Command.Execute(CommandParameter);

        try
        {
            await _circle.ScaleToAsync(0.88, 70, Easing.CubicOut);
            await _circle.ScaleToAsync(1, 110, Easing.CubicOut);
        }
        catch { /* la vista pudo desaparecer durante la animación */ }
    }
}
