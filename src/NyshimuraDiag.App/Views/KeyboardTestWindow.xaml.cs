using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NyshimuraDiag.App.Views;

public partial class KeyboardTestWindow : Window
{
    private readonly Dictionary<Key, Border> _keyVisuals = new();
    private readonly HashSet<Key> _tested = new();

    public KeyboardTestWindow()
    {
        InitializeComponent();
        BuildKeyboardLayout();
        PreviewKeyDown += OnKeyDown;
        PreviewKeyUp += OnKeyUp;
    }

    private void BuildKeyboardLayout()
    {
        var rows = new (string Label, Key Key, double Width)[][]
        {
            new[] { ("ESC", Key.Escape, 52.0), ("F1", Key.F1, 46.0), ("F2", Key.F2, 46.0), ("F3", Key.F3, 46.0), ("F4", Key.F4, 46.0), ("F5", Key.F5, 46.0), ("F6", Key.F6, 46.0), ("F7", Key.F7, 46.0), ("F8", Key.F8, 46.0), ("F9", Key.F9, 46.0), ("F10", Key.F10, 46.0), ("F11", Key.F11, 46.0), ("F12", Key.F12, 46.0), ("DEL", Key.Delete, 54.0) },
            new[] { ("1", Key.D1, 52.0), ("2", Key.D2, 52.0), ("3", Key.D3, 52.0), ("4", Key.D4, 52.0), ("5", Key.D5, 52.0), ("6", Key.D6, 52.0), ("7", Key.D7, 52.0), ("8", Key.D8, 52.0), ("9", Key.D9, 52.0), ("0", Key.D0, 52.0), ("-", Key.OemMinus, 52.0), ("=", Key.OemPlus, 52.0), ("BACKSPACE", Key.Back, 110.0) },
            new[] { ("TAB", Key.Tab, 76.0), ("Q", Key.Q, 52.0), ("W", Key.W, 52.0), ("E", Key.E, 52.0), ("R", Key.R, 52.0), ("T", Key.T, 52.0), ("Y", Key.Y, 52.0), ("U", Key.U, 52.0), ("I", Key.I, 52.0), ("O", Key.O, 52.0), ("P", Key.P, 52.0), ("[", Key.OemOpenBrackets, 52.0), ("]", Key.OemCloseBrackets, 52.0), ("ENTER", Key.Return, 86.0) },
            new[] { ("CAPS", Key.Capital, 86.0), ("A", Key.A, 52.0), ("S", Key.S, 52.0), ("D", Key.D, 52.0), ("F", Key.F, 52.0), ("G", Key.G, 52.0), ("H", Key.H, 52.0), ("J", Key.J, 52.0), ("K", Key.K, 52.0), ("L", Key.L, 52.0), (";", Key.OemSemicolon, 52.0), ("'", Key.OemQuotes, 52.0), ("\\", Key.Oem5, 62.0) },
            new[] { ("SHIFT", Key.LeftShift, 108.0), ("Z", Key.Z, 52.0), ("X", Key.X, 52.0), ("C", Key.C, 52.0), ("V", Key.V, 52.0), ("B", Key.B, 52.0), ("N", Key.N, 52.0), ("M", Key.M, 52.0), (",", Key.OemComma, 52.0), (".", Key.OemPeriod, 52.0), ("/", Key.OemQuestion, 52.0), ("R-SHIFT", Key.RightShift, 108.0) },
            new[] { ("CTRL", Key.LeftCtrl, 76.0), ("WIN", Key.LWin, 64.0), ("ALT", Key.LeftAlt, 64.0), ("ESPAÇO", Key.Space, 280.0), ("ALT", Key.RightAlt, 64.0), ("←", Key.Left, 48.0), ("↑", Key.Up, 48.0), ("↓", Key.Down, 48.0), ("→", Key.Right, 48.0) }
        };

        foreach (var row in rows)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
            foreach (var (label, key, width) in row)
            {
                var b = new Border
                {
                    Width = width,
                    Height = 44,
                    Margin = new Thickness(3, 0, 3, 0),
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = label,
                        Foreground = Brushes.White,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 11.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                _keyVisuals[key] = b;
                sp.Children.Add(b);
            }
            RowsPanel.Children.Add(sp);
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = true;
        _tested.Add(k);
        LastKeyText.Text = $"Última tecla pressionada: {k}";
        TestedCountText.Text = $"Teclas testadas: {_tested.Count}";

        if (_keyVisuals.TryGetValue(k, out var b))
            b.Background = new SolidColorBrush(Color.FromRgb(14, 165, 233));
    }

    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_keyVisuals.TryGetValue(k, out var b))
            b.Background = new SolidColorBrush(Color.FromRgb(22, 163, 74));
    }

    private void ClearBtn_Click(object sender, RoutedEventArgs e)
    {
        _tested.Clear();
        TestedCountText.Text = "Teclas testadas: 0";
        foreach (var b in _keyVisuals.Values)
            b.Background = new SolidColorBrush(Color.FromRgb(30, 41, 59));
    }
}
