using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tf2HudIde.Core.Scheme;

namespace Tf2HudIde.App.Controls;

public partial class DuoColorPickerControl : UserControl
{
    private bool _suppress;
    private string? _selectedToken;
    private SchemeIndex? _scheme;

    public static readonly DependencyProperty SwatchBrushProperty =
        DependencyProperty.Register(nameof(SwatchBrush), typeof(Brush), typeof(DuoColorPickerControl),
            new PropertyMetadata(Brushes.White));

    public Brush SwatchBrush
    {
        get => (Brush)GetValue(SwatchBrushProperty);
        set => SetValue(SwatchBrushProperty, value);
    }

    public event EventHandler<string>? ColorPicked;

    public DuoColorPickerControl()
    {
        InitializeComponent();
    }

    public void SetValueFromVdf(string? rawOrToken, SchemeIndex? scheme, bool allowTokenSelection = true)
    {
        _scheme = scheme;
        _selectedToken = null;
        TokensHeader.Visibility = allowTokenSelection ? Visibility.Visible : Visibility.Collapsed;
        TokenChipsPanel.Visibility = allowTokenSelection ? Visibility.Visible : Visibility.Collapsed;

        byte r = 255, g = 255, b = 255, a = 255;
        if (!string.IsNullOrWhiteSpace(rawOrToken))
        {
            if (SchemeIndexer.TryParseRgba(rawOrToken, out byte pr, out byte pg, out byte pb, out byte pa))
            {
                r = pr; g = pg; b = pb; a = pa;
            }
            else if (scheme != null && scheme.Colors.TryGetValue(rawOrToken.Trim(), out var def))
            {
                r = def.R; g = def.G; b = def.B; a = def.A;
                _selectedToken = def.Name;
            }
        }

        SetRgba(r, g, b, a);
        BuildTokenChips();
    }

    private void SetRgba(byte r, byte g, byte b, byte a)
    {
        _suppress = true;
        RSlider.Value = r;
        GSlider.Value = g;
        BSlider.Value = b;
        ASlider.Value = a;
        RValText.Text = r.ToString();
        GValText.Text = g.ToString();
        BValText.Text = b.ToString();
        AValText.Text = a.ToString();
        HexBox.Text = $"#{r:X2}{g:X2}{b:X2}{a:X2}";
        UpdateVisualPreview(r, g, b, a);
        _suppress = false;
    }

    private void UpdateVisualPreview(byte r, byte g, byte b, byte a)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        SwatchBrush = brush;
        LargePreview.Background = brush;
        RgbaPreviewLabel.Text = _selectedToken != null
            ? $"{_selectedToken} ({r} {g} {b} {a})"
            : $"{r} {g} {b} {a}";
    }

    private void BuildTokenChips()
    {
        TokenChipsPanel.Children.Clear();
        if (_scheme == null) return;

        foreach (var tok in _scheme.Colors.Values
                     .Where(c => c.Name.StartsWith("G_", StringComparison.OrdinalIgnoreCase))
                     .Take(8))
        {
            var btn = new Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 4, 4),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{tok.Name} ({tok.RawValue})",
                Background = new SolidColorBrush(Color.FromArgb(tok.A, tok.R, tok.G, tok.B)),
                BorderBrush = TryFindResource("BorderBrushStrong") as Brush ?? Brushes.Gray,
                BorderThickness = new Thickness(1.5)
            };
            var captured = tok;
            btn.Click += (_, _) =>
            {
                _selectedToken = captured.Name;
                SetRgba(captured.R, captured.G, captured.B, captured.A);
            };
            TokenChipsPanel.Children.Add(btn);
        }
    }

    private void SwatchButton_Click(object sender, RoutedEventArgs e)
    {
        PickerPopup.IsOpen = !PickerPopup.IsOpen;
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppress) return;
        _selectedToken = null;
        byte r = (byte)RSlider.Value;
        byte g = (byte)GSlider.Value;
        byte b = (byte)BSlider.Value;
        byte a = (byte)ASlider.Value;
        SetRgba(r, g, b, a);
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppress) return;
        var hex = HexBox.Text.Trim().TrimStart('#');
        if (hex.Length is 6 or 8 &&
            byte.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            byte a = 255;
            if (hex.Length == 8 && !byte.TryParse(hex[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a))
                return;

            _selectedToken = null;
            _suppress = true;
            RSlider.Value = r; GSlider.Value = g; BSlider.Value = b; ASlider.Value = a;
            RValText.Text = r.ToString(); GValText.Text = g.ToString(); BValText.Text = b.ToString(); AValText.Text = a.ToString();
            UpdateVisualPreview(r, g, b, a);
            _suppress = false;
        }
    }

    public void ApplyColor_ForPopupOpenAndHex(string hex)
    {
        PickerPopup.IsOpen = true;
        HexBox.Text = hex;
        ApplyColor_Click(this, new RoutedEventArgs());
    }

    private void ApplyColor_Click(object sender, RoutedEventArgs e)
    {
        PickerPopup.IsOpen = false;
        string result = _selectedToken ?? $"{(byte)RSlider.Value} {(byte)GSlider.Value} {(byte)BSlider.Value} {(byte)ASlider.Value}";
        ColorPicked?.Invoke(this, result);
    }
}
