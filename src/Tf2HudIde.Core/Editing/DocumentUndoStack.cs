namespace Tf2HudIde.Core.Editing;

public sealed class DocumentUndoStack
{
    private sealed class FileHistory
    {
        public string CurrentText { get; set; } = string.Empty;
        public Stack<string> Undo { get; } = new();
        public Stack<string> Redo { get; } = new();
    }

    private readonly Dictionary<string, FileHistory> _histories = new(StringComparer.OrdinalIgnoreCase);
    private const int MaxEntries = 100;

    public void EnsureInitialized(string filePath, string initialText)
    {
        var key = Canonical(filePath);
        if (!_histories.ContainsKey(key))
            _histories[key] = new FileHistory { CurrentText = initialText };
    }

    public void PushSnapshot(string filePath, string newText)
    {
        var key = Canonical(filePath);
        if (!_histories.TryGetValue(key, out var hist))
        {
            _histories[key] = new FileHistory { CurrentText = newText };
            return;
        }

        if (string.Equals(hist.CurrentText, newText, StringComparison.Ordinal))
            return;

        hist.Undo.Push(hist.CurrentText);
        if (hist.Undo.Count > MaxEntries)
        {
            var trimmed = hist.Undo.Take(MaxEntries).Reverse().ToList();
            hist.Undo.Clear();
            foreach (var item in trimmed) hist.Undo.Push(item);
        }

        hist.CurrentText = newText;
        hist.Redo.Clear();
    }

    public bool CanUndo(string? filePath) =>
        filePath != null && _histories.TryGetValue(Canonical(filePath), out var h) && h.Undo.Count > 0;

    public bool CanRedo(string? filePath) =>
        filePath != null && _histories.TryGetValue(Canonical(filePath), out var h) && h.Redo.Count > 0;

    public string? Undo(string filePath, string liveText)
    {
        var key = Canonical(filePath);
        if (!_histories.TryGetValue(key, out var hist) || hist.Undo.Count == 0)
            return null;

        hist.Redo.Push(liveText);
        var prev = hist.Undo.Pop();
        hist.CurrentText = prev;
        return prev;
    }

    public string? Redo(string filePath, string liveText)
    {
        var key = Canonical(filePath);
        if (!_histories.TryGetValue(key, out var hist) || hist.Redo.Count == 0)
            return null;

        hist.Undo.Push(liveText);
        var next = hist.Redo.Pop();
        hist.CurrentText = next;
        return next;
    }

    private static string Canonical(string path) =>
        string.IsNullOrEmpty(path) ? string.Empty : Path.GetFullPath(path);
}
