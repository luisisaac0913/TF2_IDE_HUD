using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.App.Controls;

public partial class AnimTimelineControl : UserControl
{
    public event EventHandler<int>? LineClicked;

    public AnimTimelineControl()
    {
        InitializeComponent();
    }

    public void LoadAnimations(HudAnimationsDocument doc)
    {
        EventsHost.Children.Clear();
        EventCountLabel.Text = $"{doc.Events.Count} eventos";

        var cardStyle = TryFindResource("DuoCardStyle") as Style;
        var textPrimary = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White;
        var textSecondary = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
        var purple = TryFindResource("DuoPurpleBrush") as Brush ?? Brushes.MediumPurple;
        var blue = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;
        var green = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
        var bgAlt = TryFindResource("BgSurfaceAltBrush") as Brush ?? Brushes.DimGray;

        foreach (var ev in doc.Events)
        {
            var card = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10) };
            var stack = new StackPanel();

            var headerBtn = new Button
            {
                Style = TryFindResource("DuoSecondaryButton") as Style,
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 0, 8),
                Content = $"event {ev.Name} (Línea {ev.HeaderLine})"
            };
            int headerLine = ev.HeaderLine;
            headerBtn.Click += (_, _) => LineClicked?.Invoke(this, headerLine);
            stack.Children.Add(headerBtn);

            double maxTime = Math.Max(0.5, ev.Commands
                .Where(c => !c.IsBlankOrCommentOnly)
                .Select(c => c.Delay + Math.Max(0.05, c.Duration))
                .DefaultIfEmpty(0.5)
                .Max());

            foreach (var cmd in ev.Commands)
            {
                if (cmd.IsBlankOrCommentOnly) continue;

                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var label = new TextBlock
                {
                    Text = cmd.IsCommentedTemplate
                        ? $"[//#] {cmd.CommandType} {cmd.Element}"
                        : string.IsNullOrEmpty(cmd.Property)
                            ? $"{cmd.CommandType} {cmd.Element}"
                            : $"{cmd.Element}.{cmd.Property} → {cmd.TargetValue}",
                    FontSize = 11.5,
                    Foreground = cmd.IsCommentedTemplate ? textSecondary : textPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                int line = cmd.LineNumber;
                label.MouseLeftButtonUp += (_, _) => LineClicked?.Invoke(this, line);
                Grid.SetColumn(label, 0);
                row.Children.Add(label);

                var track = new Grid { Height = 18, Background = bgAlt, ClipToBounds = true };
                double startFrac = Math.Clamp(cmd.Delay / maxTime, 0, 0.95);
                double widthFrac = Math.Clamp(Math.Max(0.04, cmd.Duration / maxTime), 0.04, 1.0 - startFrac);

                var barBorder = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = cmd.CommandType.Equals("Animate", StringComparison.OrdinalIgnoreCase)
                        ? (cmd.IsCommentedTemplate ? purple : blue)
                        : green,
                    Opacity = cmd.IsCommentedTemplate ? 0.45 : 0.9,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Width = Math.Max(22, widthFrac * 280),
                    Margin = new Thickness(startFrac * 280, 2, 0, 2),
                    ToolTip = $"{cmd.CommandType} | Delay: {cmd.Delay:0.##}s | Dur: {cmd.Duration:0.##}s | {cmd.Interpolator}"
                };
                barBorder.Child = new TextBlock
                {
                    Text = $"{cmd.Delay:0.##}s + {cmd.Duration:0.##}s",
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(5, 0, 5, 0)
                };
                track.Children.Add(barBorder);
                Grid.SetColumn(track, 1);
                row.Children.Add(track);

                stack.Children.Add(row);
            }

            card.Child = stack;
            EventsHost.Children.Add(card);
        }
    }
}
