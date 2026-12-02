using System.Text;

namespace Tf2HudIde.Core.Vdf;

public enum VdfDiagnosticSeverity
{
    Info,
    Warning,
    Error
}

public sealed record VdfDiagnostic(
    string FilePath,
    int Line,
    int Column,
    VdfDiagnosticSeverity Severity,
    string Message,
    string Code = "VDF001"
);

public abstract class VdfNode
{
    public string LeadingTrivia { get; set; } = string.Empty;
    public string InlineTrivia { get; set; } = string.Empty;
    public int Line { get; set; }
    public int Column { get; set; }
    public VdfSectionNode? Parent { get; internal set; }
}

public sealed class VdfDirectiveNode : VdfNode
{
    public string Directive { get; set; } = "#base";
    public string BetweenDirectiveAndPathTrivia { get; set; } = " ";
    public string Path { get; set; } = string.Empty;
    public string PathRaw { get; set; } = "\"\"";
}

public sealed class VdfPropertyNode : VdfNode
{
    public string Key { get; set; } = string.Empty;
    public string KeyRaw { get; set; } = string.Empty;
    public string BetweenKeyAndValueTrivia { get; set; } = "\t";
    public string Value { get; set; } = string.Empty;
    public string ValueRaw { get; set; } = "\"\"";
    public bool ValueQuoted { get; set; } = true;
    public string BetweenValueAndConditionTrivia { get; set; } = string.Empty;
    public string? Condition { get; set; }
    public int ValueStartLine { get; set; }
    public int ValueStartColumn { get; set; }

    public void UpdateValue(string newValue)
    {
        Value = newValue;
        ValueRaw = ValueQuoted
            ? $"\"{EscapeQuoted(newValue)}\""
            : newValue;
    }

    internal static string EscapeQuoted(string s) => s.Replace("\"", "\\\"");
}

public sealed class VdfSectionNode : VdfNode
{
    public string Key { get; set; } = string.Empty;
    public string KeyRaw { get; set; } = string.Empty;
    public string BetweenKeyAndConditionTrivia { get; set; } = string.Empty;
    public string? Condition { get; set; }
    public string BeforeOpenBraceTrivia { get; set; } = "\n";
    public List<VdfNode> Children { get; } = [];
    public string ClosingLeadingTrivia { get; set; } = string.Empty;
    public bool HasClosingBrace { get; set; } = true;

    public IEnumerable<VdfSectionNode> Sections => Children.OfType<VdfSectionNode>();
    public IEnumerable<VdfPropertyNode> Properties => Children.OfType<VdfPropertyNode>();

    public VdfSectionNode? FindSection(string key, string activePlatform = "WINDOWS")
    {
        VdfSectionNode? fallback = null;
        foreach (var s in Sections)
        {
            if (!string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrWhiteSpace(s.Condition))
            {
                fallback ??= s;
                continue;
            }
            if (MatchesCondition(s.Condition, activePlatform))
                return s;
        }
        return fallback;
    }

    public VdfSectionNode? FindSectionRecursive(string key, string activePlatform = "WINDOWS")
    {
        var direct = FindSection(key, activePlatform);
        if (direct != null) return direct;
        foreach (var child in Sections)
        {
            if (!string.IsNullOrWhiteSpace(child.Condition) && !MatchesCondition(child.Condition, activePlatform))
                continue;
            var found = child.FindSectionRecursive(key, activePlatform);
            if (found != null) return found;
        }
        return null;
    }

    public IEnumerable<VdfPropertyNode> FindProperties(string key) =>
        Properties.Where(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    public string? GetValue(string key, bool preferMinmode = false, string activePlatform = "WINDOWS")
    {
        if (preferMinmode)
        {
            var minVal = SelectByCondition(FindProperties(key + "_minmode"), activePlatform);
            if (minVal != null) return minVal.Value;
        }
        var normal = SelectByCondition(FindProperties(key), activePlatform);
        return normal?.Value;
    }

    public VdfPropertyNode? GetProperty(string key, bool preferMinmode = false, string activePlatform = "WINDOWS")
    {
        if (preferMinmode)
        {
            var minProp = SelectByCondition(FindProperties(key + "_minmode"), activePlatform);
            if (minProp != null) return minProp;
        }
        return SelectByCondition(FindProperties(key), activePlatform);
    }

    public VdfPropertyNode SetOrAddProperty(string key, string value, string? condition = null, string? defaultIndent = null)
    {
        var existing = Properties.FirstOrDefault(p =>
            string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Condition ?? string.Empty, condition ?? string.Empty, StringComparison.OrdinalIgnoreCase));

        if (existing == null && condition == null)
        {
            // If TF2 conditional property like [$WIN32]/[$WINDOWS] exists, update it so GetValue("WINDOWS") won't read stale data
            existing = Properties.FirstOrDefault(p =>
                string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(p.Condition) &&
                MatchesCondition(p.Condition, "WINDOWS"));
        }

        if (existing != null)
        {
            existing.UpdateValue(value);
            return existing;
        }

        var indent = defaultIndent ?? InferChildIndent();
        var newline = InferNewline();
        var prop = new VdfPropertyNode
        {
            Parent = this,
            LeadingTrivia = $"{newline}{indent}",
            Key = key,
            KeyRaw = $"\"{key}\"",
            BetweenKeyAndValueTrivia = "\t\t",
            Value = value,
            ValueQuoted = true,
            ValueRaw = $"\"{VdfPropertyNode.EscapeQuoted(value)}\"",
            BetweenValueAndConditionTrivia = condition != null ? " " : string.Empty,
            Condition = condition,
            InlineTrivia = string.Empty
        };
        Children.Add(prop);
        return prop;
    }

    public string InferChildIndent()
    {
        var first = Children.FirstOrDefault(c => !string.IsNullOrEmpty(c.LeadingTrivia));
        if (first != null)
        {
            var idx = Math.Max(first.LeadingTrivia.LastIndexOf('\n'), first.LeadingTrivia.LastIndexOf('\r'));
            if (idx >= 0 && idx + 1 < first.LeadingTrivia.Length)
                return first.LeadingTrivia[(idx + 1)..];
        }
        return "\t\t";
    }

    public string InferNewline()
    {
        foreach (var child in Children)
        {
            if (child.LeadingTrivia.Contains("\r\n")) return "\r\n";
            if (child.LeadingTrivia.Contains('\n')) return "\n";
        }
        return "\r\n";
    }

    public static VdfPropertyNode? SelectByCondition(IEnumerable<VdfPropertyNode> candidates, string activePlatform)
    {
        VdfPropertyNode? fallback = null;
        foreach (var prop in candidates)
        {
            if (string.IsNullOrWhiteSpace(prop.Condition))
            {
                fallback ??= prop;
                continue;
            }

            if (MatchesCondition(prop.Condition, activePlatform))
                return prop;
        }
        return fallback;
    }

    public static bool MatchesCondition(string condition, string activePlatform = "WINDOWS")
    {
        var c = condition.Trim();
        if (!c.StartsWith('[') || !c.EndsWith(']')) return true;
        var inner = c[1..^1].Trim().ToUpperInvariant();
        var negated = inner.StartsWith('!');
        var token = negated ? inner[1..].Trim() : inner;

        bool match = token switch
        {
            "$WIN32" => true,
            "$WINDOWS" => activePlatform.Equals("WINDOWS", StringComparison.OrdinalIgnoreCase),
            "$POSIX" => activePlatform.Equals("POSIX", StringComparison.OrdinalIgnoreCase),
            "$OSX" => activePlatform.Equals("OSX", StringComparison.OrdinalIgnoreCase),
            "$LINUX" => activePlatform.Equals("LINUX", StringComparison.OrdinalIgnoreCase),
            "$X360" => false,
            "$DECK" => false,
            _ => true
        };
        return negated ? !match : match;
    }
}

public sealed class VdfDocument
{
    public string FilePath { get; set; } = string.Empty;
    public bool HasUtf8Bom { get; set; }
    public List<VdfNode> Nodes { get; } = [];
    public string TrailingTrivia { get; set; } = string.Empty;
    public List<VdfDiagnostic> Diagnostics { get; } = [];

    public IEnumerable<VdfDirectiveNode> Directives => Nodes.OfType<VdfDirectiveNode>();
    public IEnumerable<VdfSectionNode> RootSections => Nodes.OfType<VdfSectionNode>();
    public VdfSectionNode? PrimarySection => RootSections.FirstOrDefault();

    public string ToText() => VdfSerializer.Serialize(this);
}

public static class VdfSerializer
{
    public static string Serialize(VdfDocument doc)
    {
        var sb = new StringBuilder(4096);
        foreach (var node in doc.Nodes)
            WriteNode(sb, node);
        sb.Append(doc.TrailingTrivia);
        return sb.ToString();
    }

    private static void WriteNode(StringBuilder sb, VdfNode node)
    {
        sb.Append(node.LeadingTrivia);
        switch (node)
        {
            case VdfDirectiveNode dir:
                sb.Append(dir.Directive);
                sb.Append(dir.BetweenDirectiveAndPathTrivia);
                sb.Append(dir.PathRaw);
                sb.Append(dir.InlineTrivia);
                break;

            case VdfPropertyNode prop:
                sb.Append(prop.KeyRaw);
                sb.Append(prop.BetweenKeyAndValueTrivia);
                sb.Append(prop.ValueRaw);
                if (!string.IsNullOrEmpty(prop.Condition))
                {
                    sb.Append(prop.BetweenValueAndConditionTrivia);
                    sb.Append(prop.Condition);
                }
                sb.Append(prop.InlineTrivia);
                break;

            case VdfSectionNode sec:
                sb.Append(sec.KeyRaw);
                if (!string.IsNullOrEmpty(sec.Condition))
                {
                    sb.Append(sec.BetweenKeyAndConditionTrivia);
                    sb.Append(sec.Condition);
                }
                sb.Append(sec.BeforeOpenBraceTrivia);
                sb.Append('{');
                foreach (var child in sec.Children)
                    WriteNode(sb, child);
                sb.Append(sec.ClosingLeadingTrivia);
                if (sec.HasClosingBrace)
                    sb.Append('}');
                sb.Append(sec.InlineTrivia);
                break;
        }
    }
}
