using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace NyshimuraDiag.App.Views;

public partial class DeadPixelWindow : Window
{
    private readonly (string Name, Color Color)[] _colors =
    {
        ("Vermelho", Colors.Red),
        ("Verde", Colors.Lime),
        ("Azul", Colors.Blue),
        ("Branco", Colors.White),
        ("Preto", Colors.Black),
        ("Cinza 50%", Color.FromRgb(128, 128, 128)),
        ("Ciano", Colors.Cyan),
        ("Magenta", Colors.Magenta),
        ("Amarelo", Colors.Yellow)
    };
    private int _index;

    public DeadPixelWindow()
    {
        InitializeComponent();
        ApplyColor();
        MouseLeftButtonDown += (_, _) => NextColor();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key is Key.Space or Key.Right or Key.Enter) NextColor();
            else if (e.Key == Key.Left) { _index = (_index - 1 + _colors.Length) % _colors.Length; ApplyColor(); }
            else if (e.Key == Key.H) HintBanner.Visibility = HintBanner.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        };
    }

    private void NextColor()
    {
        _index = (_index + 1) % _colors.Length;
        ApplyColor();
    }

    private void ApplyColor()
    {
        var (name, color) = _colors[_index];
        var brush = new SolidColorBrush(color);
        Background = brush;
        RootGrid.Background = brush;
        HintText.Text = $"TESTE DE DEAD PIXEL ({name} — {_index + 1}/{_colors.Length}) — Clique ou ESPAÇO troca cor | H oculta barra | ESC sai";
    }
}
