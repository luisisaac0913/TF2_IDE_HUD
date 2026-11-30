using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tf2HudIde.Core.Assets;

namespace Tf2HudIde.App.Controls;

public partial class CrosshairPickerControl : UserControl
{
    public event EventHandler<string>? CrosshairSelected;

    public CrosshairPickerControl()
    {
        InitializeComponent();
    }

    public void LoadCrosshairs(string projectRoot, string currentImagePath, Color tint)
    {
        ItemsPanel.Children.Clear();
        CurrentLabel.Text = Path.GetFileName(currentImagePath);

        var xhairDir = Path.Combine(projectRoot, "materials", "vgui", "replay", "thumbnails", "xhairs");
        if (!Directory.Exists(xhairDir)) return;

        foreach (var vtfPath in Directory.GetFiles(xhairDir, "*.vtf").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var bmp = DecodeToBitmap(vtfPath, tint);
            if (bmp == null) continue;

            var name = Path.GetFileNameWithoutExtension(vtfPath);
            var relImage = $"replay/thumbnails/xhairs/{name}";

            if (string.Equals(relImage, currentImagePath, StringComparison.OrdinalIgnoreCase) ||
                currentImagePath.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase))
            {
                CurrentPreview.Source = bmp;
                CurrentLabel.Text = name;
            }

            var btn = new Button
            {
                Style = TryFindResource("DuoSecondaryButton") as Style,
                Width = 52,
                Height = 52,
                Margin = new Thickness(3),
                Padding = new Thickness(4),
                ToolTip = relImage
            };
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(new Image { Source = bmp, Width = 26, Height = 26 });
            stack.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 9,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray
            });
            btn.Content = stack;
            btn.Click += (_, _) =>
            {
                CurrentPreview.Source = bmp;
                CurrentLabel.Text = name;
                GalleryPopup.IsOpen = false;
                CrosshairSelected?.Invoke(this, relImage);
            };
            ItemsPanel.Children.Add(btn);
        }
    }

    public static BitmapSource? DecodeToBitmap(string vtfPath, Color? tint = null)
    {
        var decoded = VtfDecoder.DecodeFile(vtfPath);
        if (decoded == null) return null;

        var pixels = (byte[])decoded.Bgra32Pixels.Clone();
        if (tint.HasValue)
        {
            var t = tint.Value;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = (byte)(pixels[i] * t.B / 255);
                pixels[i + 1] = (byte)(pixels[i + 1] * t.G / 255);
                pixels[i + 2] = (byte)(pixels[i + 2] * t.R / 255);
                pixels[i + 3] = (byte)(pixels[i + 3] * t.A / 255);
            }
        }

        var wb = BitmapSource.Create(decoded.Width, decoded.Height, 96, 96, PixelFormats.Bgra32, null, pixels, decoded.Width * 4);
        wb.Freeze();
        return wb;
    }

    private void PickerBtn_Click(object sender, RoutedEventArgs e)
    {
        GalleryPopup.IsOpen = !GalleryPopup.IsOpen;
    }
}
