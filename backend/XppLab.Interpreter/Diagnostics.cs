namespace XppLab.Interpreter;

public enum DiagnosticSeverity { Error, Warning, Info }

public readonly record struct SourceSpan(int Offset, int Length, int Line, int Column, int EndLine, int EndColumn)
{
    public static SourceSpan None => new(0, 0, 1, 1, 1, 1);
    public override string ToString() => $"{Line}:{Column}";
}

public sealed record Diagnostic(
    DiagnosticSeverity Severity,
    string Code,
    string Message,
    SourceSpan Span,
    string Phase)
{
    public override string ToString() => $"{Phase} {Severity} {Code} at {Span.Line}:{Span.Column}: {Message}";
}

public enum TokenKind
{
    EndOfFile,
    Identifier,
    IntLiteral,
    Int64Literal,
    RealLiteral,
    StringLiteral,
    TrueKeyword,
    FalseKeyword,
    TypeKeyword,
    Keyword,
    Plus,
    Minus,
    Star,
    Slash,
    Percent,
    Assign,
    PlusAssign,
    MinusAssign,
    StarAssign,
    SlashAssign,
    PlusPlus,
    MinusMinus,
    EqualEqual,
    NotEqual,
    Less,
    LessEqual,
    Greater,
    GreaterEqual,
    AndAnd,
    OrOr,
    Bang,
    LeftParen,
    RightParen,
    LeftBrace,
    RightBrace,
    LeftBracket,
    RightBracket,
    Comma,
    Semicolon,
    Dot,
    Colon,
    ColonColon,
    Unknown
}

public sealed record Token(TokenKind Kind, string Text, object? Value, SourceSpan Span);

public sealed class DiagnosticBag
{
    private readonly List<Diagnostic> _items = new();
    public IReadOnlyList<Diagnostic> Items => _items;
    public bool HasErrors => _items.Any(d => d.Severity == DiagnosticSeverity.Error);

    public void Add(DiagnosticSeverity severity, string code, string message, SourceSpan span, string phase = "syntax")
        => _items.Add(new Diagnostic(severity, code, message, span, phase));

    public void Error(string code, string message, SourceSpan span, string phase = "syntax")
        => Add(DiagnosticSeverity.Error, code, message, span, phase);

    public void Warning(string code, string message, SourceSpan span, string phase = "syntax")
        => Add(DiagnosticSeverity.Warning, code, message, span, phase);
}
