using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Tf2HudIde.App.Controls;

public partial class VdfCodeEditor : UserControl
{
    private bool _suppressTextChanged;
    private int _lastSearchIndex;

    public event EventHandler<string>? TextModified;

    public VdfCodeEditor()
    {
        InitializeComponent();
    }

    public string Text
    {
        get => EditorBox.Text;
        set
        {
            _suppressTextChanged = true;
            EditorBox.Text = value ?? string.Empty;
            UpdateLineNumbers();
            _suppressTextChanged = false;
        }
    }

    public void GoToLine(int line)
    {
        if (line < 1) return;
        var text = EditorBox.Text;
        int currentLine = 1;
        int offset = 0;

        for (int i = 0; i < text.Length && currentLine < line; i++)
        {
            if (text[i] == '\n')
            {
                currentLine++;
                offset = i + 1;
            }
        }

        int endOfLine = text.IndexOf('\n', offset);
        if (endOfLine < 0) endOfLine = text.Length;
        int len = Math.Max(0, endOfLine - offset);

        EditorBox.Focus();
        EditorBox.Select(offset, len);
        int lineIdx = EditorBox.GetLineIndexFromCharacterIndex(offset);
        if (lineIdx >= 0) EditorBox.ScrollToLine(lineIdx);
    }

    public void OpenSearch()
    {
        SearchBar.Visibility = Visibility.Visible;
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void UpdateLineNumbers()
    {
        var text = EditorBox.Text;
        int lineCount = 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') lineCount++;
        }

        var sb = new StringBuilder(lineCount * 5);
        for (int i = 1; i <= lineCount; i++)
        {
            sb.Append(i);
            if (i < lineCount) sb.Append('\n');
        }
        LineNumbersText.Text = sb.ToString();
    }

    private void EditorBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateLineNumbers();
        if (!_suppressTextChanged)
            TextModified?.Invoke(this, EditorBox.Text);
    }

    private void EditorBox_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        LineScroll.ScrollToVerticalOffset(e.VerticalOffset);
    }

    private void EditorBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OpenSearch();
            e.Handled = true;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _lastSearchIndex = 0;
        FindNext();
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            FindNext();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            SearchBar.Visibility = Visibility.Collapsed;
            EditorBox.Focus();
            e.Handled = true;
        }
    }

    private void FindNext_Click(object sender, RoutedEventArgs e) => FindNext();

    private void CloseSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBar.Visibility = Visibility.Collapsed;
        EditorBox.Focus();
    }

    private void FindNext()
    {
        var query = SearchBox.Text;
        if (string.IsNullOrEmpty(query))
        {
            SearchStatus.Text = string.Empty;
            return;
        }

        var text = EditorBox.Text;
        int idx = text.IndexOf(query, _lastSearchIndex, StringComparison.OrdinalIgnoreCase);
        if (idx < 0 && _lastSearchIndex > 0)
            idx = text.IndexOf(query, 0, StringComparison.OrdinalIgnoreCase);

        if (idx >= 0)
        {
            EditorBox.Select(idx, query.Length);
            int lineIdx = EditorBox.GetLineIndexFromCharacterIndex(idx);
            if (lineIdx >= 0) EditorBox.ScrollToLine(lineIdx);
            _lastSearchIndex = idx + query.Length;
            SearchStatus.Text = $"Línea {lineIdx + 1}";
        }
        else
        {
            SearchStatus.Text = "Sin coincidencias";
        }
    }
}
