namespace Tf2HudIde.Core.Vdf;

public static class VdfParser
{
    public static VdfDocument ParseFile(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = hasBom
            ? System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
            : System.Text.Encoding.UTF8.GetString(bytes);
        var doc = Parse(text, filePath);
        doc.HasUtf8Bom = hasBom;
        return doc;
    }

    public static VdfDocument Parse(string text, string filePath = "")
    {
        var scanner = new Scanner(text, filePath);
        return scanner.ParseDocument();
    }

    private sealed class Scanner
    {
        private readonly string _text;
        private readonly string _filePath;
        private int _pos;
        private int _line = 1;
        private int _col = 1;
        private readonly List<VdfDiagnostic> _diagnostics = [];

        public Scanner(string text, string filePath)
        {
            _text = text;
            _filePath = filePath;
        }

        public VdfDocument ParseDocument()
        {
            var doc = new VdfDocument { FilePath = _filePath };

            while (true)
            {
                var trivia = ReadLeadingTrivia();
                if (IsAtEnd)
                {
                    doc.TrailingTrivia = trivia;
                    break;
                }

                if (Peek() == '}')
                {
                    // Unexpected stray closing brace at root: record diagnostic and consume safely
                    AddDiagnostic(VdfDiagnosticSeverity.Error, "Llave de cierre '}' inesperada en la raíz.");
                    var stray = new VdfPropertyNode
                    {
                        LeadingTrivia = trivia,
                        Key = "}",
                        KeyRaw = "}",
                        BetweenKeyAndValueTrivia = string.Empty,
                        Value = string.Empty,
                        ValueRaw = string.Empty,
                        ValueQuoted = false,
                        Line = _line,
                        Column = _col
                    };
                    Advance();
                    stray.InlineTrivia = ReadInlineTrivia();
                    doc.Nodes.Add(stray);
                    continue;
                }

                var node = ParseNode(trivia, parent: null);
                if (node != null)
                    doc.Nodes.Add(node);
            }

            doc.Diagnostics.AddRange(_diagnostics);
            return doc;
        }

        private VdfNode? ParseNode(string leadingTrivia, VdfSectionNode? parent)
        {
            int startLine = _line;
            int startCol = _col;

            if (Peek() == '#')
            {
                var dir = ReadUnquotedToken();
                var gap = ReadHorizontalWhitespace();
                var (pathVal, pathRaw, _) = ReadStringOrToken();
                var inline = ReadInlineTrivia();
                return new VdfDirectiveNode
                {
                    Parent = parent,
                    LeadingTrivia = leadingTrivia,
                    Directive = dir,
                    BetweenDirectiveAndPathTrivia = gap,
                    Path = pathVal,
                    PathRaw = pathRaw,
                    InlineTrivia = inline,
                    Line = startLine,
                    Column = startCol
                };
            }

            var (keyVal, keyRaw, _) = ReadStringOrToken();
            var afterKeyTrivia = ReadTriviaIncludingNewlines();

            // Check if next token is a condition before '{' or if it's '{' directly
            string? sectionCond = null;
            string betweenKeyAndCond = string.Empty;
            string beforeBraceTrivia = afterKeyTrivia;

            if (!IsAtEnd && Peek() == '[' && LooksLikeBlockAfterCondition())
            {
                betweenKeyAndCond = afterKeyTrivia;
                sectionCond = ReadCondition();
                beforeBraceTrivia = ReadTriviaIncludingNewlines();
            }

            if (!IsAtEnd && Peek() == '{')
            {
                Advance(); // consume '{'
                var openInline = ReadInlineTrivia();
                var section = new VdfSectionNode
                {
                    Parent = parent,
                    LeadingTrivia = leadingTrivia,
                    Key = keyVal,
                    KeyRaw = keyRaw,
                    BetweenKeyAndConditionTrivia = betweenKeyAndCond,
                    Condition = sectionCond,
                    BeforeOpenBraceTrivia = beforeBraceTrivia,
                    InlineTrivia = openInline,
                    Line = startLine,
                    Column = startCol
                };

                // Note: InlineTrivia on section is after '{', wait — in VdfSerializer we put InlineTrivia after '}'!
                // Let's preserve text right after '{' as the leading trivia of the first child or ClosingLeadingTrivia!
                var pendingAfterOpenBrace = openInline;

                while (true)
                {
                    var childTrivia = pendingAfterOpenBrace + ReadLeadingTrivia();
                    pendingAfterOpenBrace = string.Empty;

                    if (IsAtEnd)
                    {
                        section.ClosingLeadingTrivia = childTrivia;
                        section.HasClosingBrace = false;
                        AddDiagnostic(VdfDiagnosticSeverity.Error, $"Falta llave de cierre '}}' para el bloque '{keyVal}'.", "VDF002", startLine, startCol);
                        break;
                    }

                    if (Peek() == '}')
                    {
                        Advance(); // consume '}'
                        section.ClosingLeadingTrivia = childTrivia;
                        section.HasClosingBrace = true;
                        section.InlineTrivia = ReadInlineTrivia();
                        break;
                    }

                    var child = ParseNode(childTrivia, section);
                    if (child != null)
                        section.Children.Add(child);
                }

                return section;
            }

            // Otherwise it's a key-value property!
            // Note: TF2 VDF allows keys and values on the same line (and rarely across whitespace, though not across newlines for value unless missing)
            var (valStr, valRaw, valQuoted, valLine, valCol) = ReadValueToken();
            string betweenValAndCond = string.Empty;
            string? cond = null;

            var hGap = ReadHorizontalWhitespace();
            if (!IsAtEnd && Peek() == '[')
            {
                betweenValAndCond = hGap;
                cond = ReadCondition();
                hGap = string.Empty;
            }

            var inlineTrivia = hGap + ReadInlineTrivia();

            return new VdfPropertyNode
            {
                Parent = parent,
                LeadingTrivia = leadingTrivia,
                Key = keyVal,
                KeyRaw = keyRaw,
                BetweenKeyAndValueTrivia = afterKeyTrivia,
                Value = valStr,
                ValueRaw = valRaw,
                ValueQuoted = valQuoted,
                BetweenValueAndConditionTrivia = betweenValAndCond,
                Condition = cond,
                InlineTrivia = inlineTrivia,
                Line = startLine,
                Column = startCol,
                ValueStartLine = valLine,
                ValueStartColumn = valCol
            };
        }

        private bool LooksLikeBlockAfterCondition()
        {
            int save = _pos;
            // Skip [...]
            while (save < _text.Length && _text[save] != ']' && _text[save] != '\n' && _text[save] != '\r')
                save++;
            if (save < _text.Length && _text[save] == ']') save++;

            // Skip whitespace and comments until '{' or non-trivia
            while (save < _text.Length)
            {
                char ch = _text[save];
                if (char.IsWhiteSpace(ch)) { save++; continue; }
                if (ch == '/' && save + 1 < _text.Length && _text[save + 1] == '/')
                {
                    while (save < _text.Length && _text[save] != '\n') save++;
                    continue;
                }
                return ch == '{';
            }
            return false;
        }

        private string ReadLeadingTrivia() => ReadTriviaIncludingNewlines();

        private string ReadTriviaIncludingNewlines()
        {
            int start = _pos;
            while (!IsAtEnd)
            {
                char ch = Peek();
                if (char.IsWhiteSpace(ch))
                {
                    Advance();
                }
                else if (ch == '/' && PeekNext() == '/')
                {
                    while (!IsAtEnd && Peek() != '\n' && Peek() != '\r')
                        Advance();
                }
                else if (ch == '/' && PeekNext() == '*')
                {
                    Advance();
                    Advance();
                    while (!IsAtEnd && !(Peek() == '*' && PeekNext() == '/'))
                        Advance();
                    if (!IsAtEnd) { Advance(); Advance(); }
                }
                else
                {
                    break;
                }
            }
            return _text[start.._pos];
        }

        private string ReadHorizontalWhitespace()
        {
            int start = _pos;
            while (!IsAtEnd && (Peek() == ' ' || Peek() == '\t'))
                Advance();
            return _text[start.._pos];
        }

        private string ReadInlineTrivia()
        {
            int start = _pos;
            while (!IsAtEnd)
            {
                char ch = Peek();
                if (ch == ' ' || ch == '\t')
                {
                    Advance();
                }
                else if (ch == '/' && PeekNext() == '/')
                {
                    while (!IsAtEnd && Peek() != '\n' && Peek() != '\r')
                        Advance();
                    break;
                }
                else
                {
                    break;
                }
            }
            return _text[start.._pos];
        }

        private (string Value, string Raw, bool Quoted) ReadStringOrToken()
        {
            if (!IsAtEnd && Peek() == '"')
            {
                var (v, r) = ReadQuoted();
                return (v, r, true);
            }
            var tok = ReadUnquotedToken();
            return (tok, tok, false);
        }

        private (string Value, string Raw, bool Quoted, int Line, int Col) ReadValueToken()
        {
            int l = _line;
            int c = _col;
            if (IsAtEnd)
                return (string.Empty, string.Empty, false, l, c);

            if (Peek() == '"')
            {
                var (v, r) = ReadQuoted();
                return (v, r, true, l, c);
            }

            if (Peek() == '}' || Peek() == '{')
            {
                AddDiagnostic(VdfDiagnosticSeverity.Error, "Se esperaba un valor pero se encontró una llave.", "VDF003", l, c);
                return (string.Empty, string.Empty, false, l, c);
            }

            var tok = ReadUnquotedToken();
            return (tok, tok, false, l, c);
        }

        private (string Value, string Raw) ReadQuoted()
        {
            int start = _pos;
            int startLine = _line;
            int startCol = _col;
            Advance(); // opening '"'
            var sb = new System.Text.StringBuilder();
            bool closed = false;

            while (!IsAtEnd)
            {
                char ch = Peek();
                if (ch == '\\' && PeekNext() == '"')
                {
                    Advance();
                    Advance();
                    sb.Append('"');
                    continue;
                }
                if (ch == '"')
                {
                    Advance();
                    closed = true;
                    break;
                }
                if (ch == '\n' || ch == '\r')
                {
                    // TF2 VDF rarely spans lines, stop safely if unclosed quote hits EOL
                    break;
                }
                sb.Append(ch);
                Advance();
            }

            if (!closed)
                AddDiagnostic(VdfDiagnosticSeverity.Warning, "Cadena con comillas sin cerrar.", "VDF004", startLine, startCol);

            return (sb.ToString(), _text[start.._pos]);
        }

        private string ReadUnquotedToken()
        {
            int start = _pos;
            while (!IsAtEnd)
            {
                char ch = Peek();
                if (char.IsWhiteSpace(ch) || ch == '{' || ch == '}' || ch == '"' || ch == '[')
                    break;
                if (ch == '/' && (PeekNext() == '/' || PeekNext() == '*'))
                    break;
                Advance();
            }
            return _text[start.._pos];
        }

        private string ReadCondition()
        {
            int start = _pos;
            while (!IsAtEnd && Peek() != ']' && Peek() != '\n' && Peek() != '\r')
                Advance();
            if (!IsAtEnd && Peek() == ']')
                Advance();
            return _text[start.._pos];
        }

        private void AddDiagnostic(VdfDiagnosticSeverity severity, string message, string code = "VDF001", int? line = null, int? col = null)
        {
            _diagnostics.Add(new VdfDiagnostic(_filePath, line ?? _line, col ?? _col, severity, message, code));
        }

        private bool IsAtEnd => _pos >= _text.Length;
        private char Peek() => _text[_pos];
        private char PeekNext() => _pos + 1 < _text.Length ? _text[_pos + 1] : '\0';

        private void Advance()
        {
            if (IsAtEnd) return;
            if (_text[_pos] == '\n')
            {
                _line++;
                _col = 1;
            }
            else
            {
                _col++;
            }
            _pos++;
        }
    }
}
