using System.Globalization;
using System.Text;

namespace XppLab.Interpreter;

/// <summary>
/// Tokenizer for the educational X++ subset. X++ keywords are case-insensitive.
/// All diagnostics carry source spans so the editor can underline the exact source range.
/// </summary>
public sealed class Lexer
{
    // Select modifiers (firstOnly, order by, join, exists, ...) are contextual: they only
    // have special meaning inside a select clause so identifiers such as `Order` and
    // collection members such as `set.exists(...)` remain valid.
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "if", "else", "while", "for", "break", "continue", "return", "class", "extends",
        "public", "private", "protected", "static", "new", "this", "super", "true", "false",
        "mod", "select", "where", "void"
    };

    private static readonly HashSet<string> TypeKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "int", "int64", "real", "str", "boolean", "void", "CustTable", "SalesTable", "SalesLine",
        "InventTable", "List", "Map", "Set", "container"
    };

    private readonly string _source;
    private readonly DiagnosticBag _diagnostics;
    private int _pos;
    private int _line = 1;
    private int _column = 1;

    public Lexer(string source, DiagnosticBag? diagnostics = null)
    {
        _source = source;
        _diagnostics = diagnostics ?? new DiagnosticBag();
    }

    public IReadOnlyList<Token> Tokenize()
    {
        var tokens = new List<Token>();
        while (true)
        {
            var token = NextToken();
            tokens.Add(token);
            if (token.Kind == TokenKind.EndOfFile) break;
        }
        return tokens;
    }

    private SourceSpan Span(int start, int startLine, int startColumn)
        => new(start, _pos - start, startLine, startColumn, _line, _column);

    private char Current => _pos < _source.Length ? _source[_pos] : '\0';
    private char Peek(int ahead = 1) => _pos + ahead < _source.Length ? _source[_pos + ahead] : '\0';

    private void Advance()
    {
        if (_pos >= _source.Length) return;
        if (_source[_pos] == '\n') { _line++; _column = 1; }
        else _column++;
        _pos++;
    }

    private Token NextToken()
    {
        while (_pos < _source.Length)
        {
            if (char.IsWhiteSpace(Current)) { Advance(); continue; }
            if (Current == '/' && Peek() == '/')
            {
                while (_pos < _source.Length && Current != '\n') Advance();
                continue;
            }
            if (Current == '/' && Peek() == '*')
            {
                var commentStart = _pos; var commentLine = _line; var commentCol = _column;
                Advance(); Advance();
                var closed = false;
                while (_pos < _source.Length)
                {
                    if (Current == '*' && Peek() == '/') { Advance(); Advance(); closed = true; break; }
                    Advance();
                }
                if (!closed) _diagnostics.Error("XPP_UNTERMINATED_COMMENT", "Block comment is not closed.", Span(commentStart, commentLine, commentCol));
                continue;
            }
            break;
        }

        int start = _pos, sl = _line, sc = _column;
        if (_pos >= _source.Length) return new Token(TokenKind.EndOfFile, string.Empty, null, Span(start, sl, sc));

        char c = Current;
        if (char.IsLetter(c) || c == '_')
        {
            while (char.IsLetterOrDigit(Current) || Current == '_') Advance();
            var text = _source[start.._pos];
            var span = Span(start, sl, sc);
            if (text.Equals("true", StringComparison.OrdinalIgnoreCase)) return new Token(TokenKind.TrueKeyword, text, true, span);
            if (text.Equals("false", StringComparison.OrdinalIgnoreCase)) return new Token(TokenKind.FalseKeyword, text, false, span);
            if (TypeKeywords.Contains(text)) return new Token(TokenKind.TypeKeyword, text, text, span);
            if (Keywords.Contains(text)) return new Token(TokenKind.Keyword, text, text, span);
            return new Token(TokenKind.Identifier, text, text, span);
        }

        if (char.IsDigit(c))
        {
            while (char.IsDigit(Current)) Advance();
            bool isReal = false;
            if (Current == '.' && char.IsDigit(Peek()))
            {
                isReal = true;
                Advance();
                while (char.IsDigit(Current)) Advance();
            }
            bool isInt64 = false;
            if (!isReal && (Current == 'L' || Current == 'l'))
            {
                isInt64 = true;
                Advance();
            }
            var text = _source[start.._pos];
            var numeric = isReal ? text : text.TrimEnd('L', 'l');
            var span = Span(start, sl, sc);
            if (isReal)
            {
                if (!decimal.TryParse(numeric, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal d))
                {
                    _diagnostics.Error("XPP_INVALID_LITERAL", $"Real literal '{text}' is out of range.", span);
                    return new Token(TokenKind.RealLiteral, text, 0m, span);
                }
                return new Token(TokenKind.RealLiteral, text, d, span);
            }
            if (isInt64)
            {
                if (!long.TryParse(numeric, NumberStyles.None, CultureInfo.InvariantCulture, out long l))
                {
                    _diagnostics.Error("XPP_INVALID_LITERAL", $"Int64 literal '{text}' is out of range.", span);
                    return new Token(TokenKind.Int64Literal, text, 0L, span);
                }
                return new Token(TokenKind.Int64Literal, text, l, span);
            }
            if (!int.TryParse(numeric, NumberStyles.None, CultureInfo.InvariantCulture, out int i))
            {
                _diagnostics.Error("XPP_INVALID_LITERAL", $"Integer literal '{text}' exceeds 32-bit int range; use an int64 literal with L suffix.", span);
                return new Token(TokenKind.IntLiteral, text, 0, span);
            }
            return new Token(TokenKind.IntLiteral, text, i, span);
        }

        if (c == '"' || c == '\'')
        {
            char quote = c;
            Advance();
            var sb = new StringBuilder();
            while (_pos < _source.Length && Current != quote)
            {
                if (Current == '\n')
                {
                    _diagnostics.Error("XPP_UNTERMINATED_STRING", "String literal must close on the same line.", Span(start, sl, sc));
                    break;
                }
                if (Current == '\\')
                {
                    Advance();
                    if (_pos >= _source.Length) break;
                    switch (Current)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case '\\': sb.Append('\\'); break;
                        case '"': sb.Append('"'); break;
                        case '\'': sb.Append('\''); break;
                        default:
                            _diagnostics.Warning("XPP_UNKNOWN_ESCAPE", $"Unknown escape sequence '\\{Current}'.", new SourceSpan(_pos - 1, 2, _line, _column - 1, _line, _column));
                            sb.Append('\\').Append(Current);
                            break;
                    }
                    Advance();
                }
                else { sb.Append(Current); Advance(); }
            }
            if (_pos < _source.Length && Current == quote) Advance();
            else _diagnostics.Error("XPP_UNTERMINATED_STRING", "String literal is not closed.", Span(start, sl, sc));
            return new Token(TokenKind.StringLiteral, _source[start.._pos], sb.ToString(), Span(start, sl, sc));
        }

        string two = _source.Substring(start, Math.Min(2, _source.Length - start));
        Token Make(TokenKind kind, int len = 1)
        {
            var text = _source.Substring(start, len);
            for (int i = 0; i < len; i++) Advance();
            return new Token(kind, text, null, Span(start, sl, sc));
        }

        switch (two)
        {
            case "==": return Make(TokenKind.EqualEqual, 2);
            case "!=": return Make(TokenKind.NotEqual, 2);
            case "<=": return Make(TokenKind.LessEqual, 2);
            case ">=": return Make(TokenKind.GreaterEqual, 2);
            case "&&": return Make(TokenKind.AndAnd, 2);
            case "||": return Make(TokenKind.OrOr, 2);
            case "+=": return Make(TokenKind.PlusAssign, 2);
            case "-=": return Make(TokenKind.MinusAssign, 2);
            case "*=": return Make(TokenKind.StarAssign, 2);
            case "/=": return Make(TokenKind.SlashAssign, 2);
            case "++": return Make(TokenKind.PlusPlus, 2);
            case "--": return Make(TokenKind.MinusMinus, 2);
            case "::": return Make(TokenKind.ColonColon, 2);
        }

        switch (c)
        {
            case '+': return Make(TokenKind.Plus);
            case '-': return Make(TokenKind.Minus);
            case '*': return Make(TokenKind.Star);
            case '/': return Make(TokenKind.Slash);
            case '%': return Make(TokenKind.Percent);
            case '=': return Make(TokenKind.Assign);
            case '<': return Make(TokenKind.Less);
            case '>': return Make(TokenKind.Greater);
            case '!': return Make(TokenKind.Bang);
            case '(': return Make(TokenKind.LeftParen);
            case ')': return Make(TokenKind.RightParen);
            case '{': return Make(TokenKind.LeftBrace);
            case '}': return Make(TokenKind.RightBrace);
            case '[': return Make(TokenKind.LeftBracket);
            case ']': return Make(TokenKind.RightBracket);
            case ',': return Make(TokenKind.Comma);
            case ';': return Make(TokenKind.Semicolon);
            case '.': return Make(TokenKind.Dot);
            case ':': return Make(TokenKind.Colon);
            default:
                Advance();
                _diagnostics.Error("XPP_UNEXPECTED_CHAR", $"Unexpected character '{c}'.", Span(start, sl, sc));
                return new Token(TokenKind.Unknown, c.ToString(), null, Span(start, sl, sc));
        }
    }
}
