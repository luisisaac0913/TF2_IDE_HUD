using System.Globalization;
using System.Text;

namespace Tf2HudIde.Core.Vdf;

public sealed class HudAnimCommand
{
    public int LineNumber { get; set; }
    public string RawLine { get; set; } = string.Empty;
    public bool IsCommentedTemplate { get; set; } // //# Animate ...
    public string CommandType { get; set; } = string.Empty; // Animate, RunEvent, StopEvent, SetVisible, etc.
    public string Element { get; set; } = string.Empty;
    public string Property { get; set; } = string.Empty;
    public string TargetValue { get; set; } = string.Empty;
    public string Interpolator { get; set; } = string.Empty;
    public double Delay { get; set; }
    public double Duration { get; set; }
    public string InlineComment { get; set; } = string.Empty;
    public bool IsBlankOrCommentOnly { get; set; }
}

public sealed class HudAnimEvent
{
    public string Name { get; set; } = string.Empty;
    public int HeaderLine { get; set; }
    public string LeadingTrivia { get; set; } = string.Empty;
    public string HeaderRaw { get; set; } = string.Empty;
    public string OpenBraceLineRaw { get; set; } = string.Empty;
    public List<HudAnimCommand> Commands { get; } = [];
    public string CloseBraceLineRaw { get; set; } = "}";
}

public sealed class HudAnimationsDocument
{
    public string FilePath { get; set; } = string.Empty;
    public string HeaderTrivia { get; set; } = string.Empty;
    public List<HudAnimEvent> Events { get; } = [];
    public string TrailingTrivia { get; set; } = string.Empty;
    public string LineEnding { get; set; } = "\r\n";

    public string ToText()
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(HeaderTrivia))
            sb.Append(HeaderTrivia);

        foreach (var ev in Events)
        {
            sb.Append(ev.LeadingTrivia);
            sb.Append(ev.HeaderRaw);
            sb.Append(ev.OpenBraceLineRaw);
            foreach (var cmd in ev.Commands)
                sb.Append(cmd.RawLine);
            sb.Append(ev.CloseBraceLineRaw);
        }

        sb.Append(TrailingTrivia);
        return sb.ToString();
    }
}

public static class HudAnimationsParser
{
    public static List<string> ParseManifest(string manifestPath)
    {
        var doc = VdfParser.ParseFile(manifestPath);
        var files = new List<string>();
        var root = doc.PrimarySection;
        if (root == null) return files;
        foreach (var prop in root.FindProperties("file"))
            files.Add(prop.Value);
        return files;
    }

    public static HudAnimationsDocument ParseFile(string path)
    {
        var text = File.ReadAllText(path);
        return Parse(text, path);
    }

    public static HudAnimationsDocument Parse(string text, string filePath = "")
    {
        var doc = new HudAnimationsDocument
        {
            FilePath = filePath,
            LineEnding = text.Contains("\r\n") ? "\r\n" : "\n"
        };

        var lines = SplitLinesPreservingNewlines(text);
        var triviaBuf = new StringBuilder();
        HudAnimEvent? current = null;

        for (int i = 0; i < lines.Count; i++)
        {
            var rawLine = lines[i];
            var trimmed = rawLine.Trim();
            int lineNum = i + 1;

            if (current == null)
            {
                if (trimmed.StartsWith("event ", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("event\t", StringComparison.OrdinalIgnoreCase))
                {
                    if (doc.Events.Count == 0 && triviaBuf.Length > 0)
                    {
                        doc.HeaderTrivia = triviaBuf.ToString();
                        triviaBuf.Clear();
                    }

                    var eventName = trimmed[5..].Trim();
                    var commentIdx = eventName.IndexOf("//", StringComparison.Ordinal);
                    if (commentIdx >= 0) eventName = eventName[..commentIdx].Trim();

                    current = new HudAnimEvent
                    {
                        Name = eventName,
                        HeaderLine = lineNum,
                        LeadingTrivia = triviaBuf.ToString(),
                        HeaderRaw = rawLine
                    };
                    triviaBuf.Clear();

                    if (i + 1 < lines.Count && lines[i + 1].Trim().StartsWith('{'))
                    {
                        i++;
                        current.OpenBraceLineRaw = lines[i];
                    }
                    continue;
                }

                triviaBuf.Append(rawLine);
            }
            else
            {
                if (trimmed.StartsWith('}'))
                {
                    current.CloseBraceLineRaw = rawLine;
                    doc.Events.Add(current);
                    current = null;
                    continue;
                }

                current.Commands.Add(ParseCommandLine(rawLine, lineNum));
            }
        }

        if (current != null)
        {
            current.CloseBraceLineRaw = string.Empty;
            doc.Events.Add(current);
        }

        doc.TrailingTrivia = triviaBuf.ToString();
        return doc;
    }

    private static HudAnimCommand ParseCommandLine(string rawLine, int lineNumber)
    {
        var cmd = new HudAnimCommand
        {
            LineNumber = lineNumber,
            RawLine = rawLine
        };

        var trimmed = rawLine.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            cmd.IsBlankOrCommentOnly = true;
            return cmd;
        }

        string work = trimmed;
        if (work.StartsWith("//#", StringComparison.Ordinal))
        {
            cmd.IsCommentedTemplate = true;
            work = work[3..].Trim();
        }
        else if (work.StartsWith("//", StringComparison.Ordinal))
        {
            cmd.IsBlankOrCommentOnly = true;
            cmd.InlineComment = trimmed;
            return cmd;
        }

        var (tokens, comment) = TokenizeAnimLine(work);
        cmd.InlineComment = comment;
        if (tokens.Count == 0)
        {
            cmd.IsBlankOrCommentOnly = true;
            return cmd;
        }

        cmd.CommandType = tokens[0];
        if (string.Equals(cmd.CommandType, "Animate", StringComparison.OrdinalIgnoreCase) && tokens.Count >= 7)
        {
            cmd.Element = tokens[1];
            cmd.Property = tokens[2];
            cmd.TargetValue = tokens[3];
            cmd.Interpolator = tokens[4];
            double.TryParse(tokens[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var delay);
            double.TryParse(tokens[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var dur);
            cmd.Delay = delay;
            cmd.Duration = dur;
        }
        else if (tokens.Count >= 2)
        {
            cmd.Element = tokens[1];
            if (tokens.Count >= 3 && double.TryParse(tokens[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var t))
                cmd.Delay = t;
        }

        return cmd;
    }

    private static (List<string> Tokens, string Comment) TokenizeAnimLine(string line)
    {
        var tokens = new List<string>();
        string comment = string.Empty;
        int i = 0;

        while (i < line.Length)
        {
            while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
            if (i >= line.Length) break;

            if (line[i] == '/' && i + 1 < line.Length && line[i + 1] == '/')
            {
                comment = line[i..];
                break;
            }

            if (line[i] == '"')
            {
                i++;
                int start = i;
                while (i < line.Length && line[i] != '"') i++;
                tokens.Add(line[start..i]);
                if (i < line.Length) i++;
            }
            else
            {
                int start = i;
                while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
                tokens.Add(line[start..i]);
            }
        }

        return (tokens, comment);
    }

    private static List<string> SplitLinesPreservingNewlines(string text)
    {
        var result = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                result.Add(text[start..(i + 1)]);
                start = i + 1;
            }
        }
        if (start < text.Length)
            result.Add(text[start..]);
        return result;
    }
}
