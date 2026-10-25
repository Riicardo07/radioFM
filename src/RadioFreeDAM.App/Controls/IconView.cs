using Microsoft.Maui.Controls.Shapes;
using Path = Microsoft.Maui.Controls.Shapes.Path;

namespace RadioFreeDAM.App.Controls;

/// <summary>
/// Dibuja un icono vectorial de <see cref="Icons"/> con el color y tamaño indicados.
/// Uso: &lt;c:IconView Glyph="{x:Static c:Icons.Play}" IconColor="White" IconSize="20" /&gt;
/// </summary>
public class IconView : ContentView
{
    private static readonly PathGeometryConverter GeometryConverter = new();

    public static readonly BindableProperty GlyphProperty =
        BindableProperty.Create(nameof(Glyph), typeof(string), typeof(IconView), null, propertyChanged: OnChanged);

    public static readonly BindableProperty IconColorProperty =
        BindableProperty.Create(nameof(IconColor), typeof(Color), typeof(IconView), Colors.White, propertyChanged: OnChanged);

    public static readonly BindableProperty IconSizeProperty =
        BindableProperty.Create(nameof(IconSize), typeof(double), typeof(IconView), 24d, propertyChanged: OnChanged);

    private readonly Path _path = new()
    {
        Aspect = Stretch.None,
        HorizontalOptions = LayoutOptions.Start,
        VerticalOptions = LayoutOptions.Start,
        InputTransparent = true
    };

    public IconView()
    {
        InputTransparent = true;
        HorizontalOptions = LayoutOptions.Center;
        VerticalOptions = LayoutOptions.Center;
        Content = _path;
        Update();
    }

    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public Color IconColor
    {
        get => (Color)GetValue(IconColorProperty);
        set => SetValue(IconColorProperty, value);
    }

    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    private static void OnChanged(BindableObject b, object o, object n) => ((IconView)b).Update();

    private void Update()
    {
        var size = IconSize <= 0 ? 24 : IconSize;
        var scale = size / 24d;

        _path.Fill = new SolidColorBrush(IconColor ?? Colors.White);
        _path.Data = string.IsNullOrWhiteSpace(Glyph)
            ? null
            : GeometryConverter.ConvertFromInvariantString(Glyph) as Geometry;
        _path.RenderTransform = new ScaleTransform { ScaleX = scale, ScaleY = scale };
        _path.WidthRequest = size;
        _path.HeightRequest = size;
        WidthRequest = size;
        HeightRequest = size;
    }
}
