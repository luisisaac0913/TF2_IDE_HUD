using System.Windows;
using System.Windows.Media;
using Tf2HudIde.Core.Packaging;

namespace Tf2HudIde.App.Controls;

public sealed record DiffRowVm(string Prefix, string LineLabel, string Text, Brush RowBrush, Brush PrefixBrush);

public partial class DiffPreviewWindow : Window
{
    public DiffPreviewWindow(string relativePath, string baseText, string currentText, bool onlyChanges = false)
    {
        InitializeComponent();
        DiffTitleText.Text = $"Diff: {relativePath}";

        var diff = HudExporter.ComputeLineDiff(baseText, currentText);
        int added = diff.Count(d => d.Kind == DiffLineKind.Added);
        int removed = diff.Count(d => d.Kind == DiffLineKind.Removed);
        DiffSummaryText.Text = $"+{added} añadidas · -{removed} eliminadas";

        var addRow = new SolidColorBrush(Color.FromArgb(42, 88, 204, 2));
        var delRow = new SolidColorBrush(Color.FromArgb(42, 255, 75, 75));
        var green = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
        var red = TryFindResource("DuoRedBrush") as Brush ?? Brushes.Red;
        var muted = TryFindResource("TextMutedBrush") as Brush ?? Brushes.Gray;

        var rows = new List<DiffRowVm>();
        foreach (var d in diff)
        {
            if (onlyChanges && d.Kind == DiffLineKind.Unchanged) continue;
            string prefix = d.Kind == DiffLineKind.Added ? "+" : d.Kind == DiffLineKind.Removed ? "-" : " ";
            string lineLbl = $"{d.BaseLine?.ToString() ?? "-"} → {d.CurrentLine?.ToString() ?? "-"}";
            Brush bg = d.Kind == DiffLineKind.Added ? addRow : d.Kind == DiffLineKind.Removed ? delRow : Brushes.Transparent;
            Brush pBrush = d.Kind == DiffLineKind.Added ? green : d.Kind == DiffLineKind.Removed ? red : muted;
            rows.Add(new DiffRowVm(prefix, lineLbl, d.Text, bg, pBrush));
        }

        DiffList.ItemsSource = rows;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
