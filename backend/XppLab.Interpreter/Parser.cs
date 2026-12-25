namespace XppLab.Interpreter;

/// <summary>
/// Recursive-descent parser with precedence-climbing expressions for the supported X++ subset.
/// Recovers at semicolons and braces; nesting and node counts are bounded.
/// </summary>
public sealed class Parser
{
    private const int MaxDepth = 64;
    private const int MaxNodes = 4000;

    private readonly IReadOnlyList<Token> _tokens;
    private readonly DiagnosticBag _diagnostics;
    private int _pos;
    private int _depth;
    private int _nodes;

    public Parser(IReadOnlyList<Token> tokens, DiagnosticBag? diagnostics = null)
    {
        _tokens = tokens;
        _diagnostics = diagnostics ?? new DiagnosticBag();
    }

    private Token Current => _pos < _tokens.Count ? _tokens[_pos] : _tokens[^1];
    private Token Peek(int ahead = 1) => _pos + ahead < _tokens.Count ? _tokens[_pos + ahead] : _tokens[^1];
    private SourceSpan CurrentSpan => Current.Span;

    private Token Advance()
    {
        var t = Current;
        if (_pos < _tokens.Count - 1) _pos++;
        return t;
    }

    private bool Is(string text) => Current.Kind != TokenKind.EndOfFile &&
        (Current.Text.Equals(text, StringComparison.OrdinalIgnoreCase));

    private bool Match(string text)
    {
        if (!Is(text)) return false;
        Advance();
        return true;
    }

    private bool MatchKind(TokenKind kind)
    {
        if (Current.Kind != kind) return false;
        Advance();
        return true;
    }

    private Token ExpectKind(TokenKind kind, string expected)
    {
        if (Current.Kind == kind) return Advance();
        _diagnostics.Error("XPP_EXPECTED_TOKEN", $"Expected {expected}, found '{Display(Current)}'.", CurrentSpan);
        return Current;
    }

    private static string Display(Token token) =>
        token.Kind == TokenKind.EndOfFile ? "end of input" : token.Text;

    private void Enter()
    {
        if (++_depth > MaxDepth)
        {
            _diagnostics.Error("XPP_NESTING_LIMIT", "Nesting depth exceeds the educational interpreter limit (64).", CurrentSpan);
            throw new ParseException();
        }
        if (++_nodes > MaxNodes)
        {
            _diagnostics.Error("XPP_SIZE_LIMIT", "Program exceeds the educational interpreter size limit.", CurrentSpan);
            throw new ParseException();
        }
    }

    private void Exit() => _depth--;

    private void LimitChain(int count)
    {
        if (count <= MaxDepth) return;
        _diagnostics.Error("XPP_NESTING_LIMIT", "Expression chain exceeds the educational interpreter limit (64).", CurrentSpan);
        throw new ParseException();
    }

    public ProgramNode ParseProgram()
    {
        var statements = new List<Statement>();
        while (Current.Kind != TokenKind.EndOfFile)
        {
            int before = _pos;
            var stmt = ParseStatement();
            if (stmt is not null) statements.Add(stmt);
            if (_pos == before) Advance(); // guarantee forward progress
        }
        return new ProgramNode(statements, new SourceSpan(0, 0, 1, 1, CurrentSpan.EndLine, CurrentSpan.EndColumn));
    }

    private void Synchronize()
    {
        while (Current.Kind != TokenKind.EndOfFile)
        {
            if (Current.Kind == TokenKind.Semicolon) { Advance(); return; }
            if (Current.Kind == TokenKind.RightBrace) return;
            if (Is("if") || Is("while") || Is("for") || Is("class") || Is("return") || Is("select")) return;
            Advance();
        }
    }

    private Statement? ParseStatement()
    {
        try
        {
            Enter();
            if (MatchKind(TokenKind.Semicolon)) return null;
            if (Current.Kind == TokenKind.LeftBrace) return ParseBlock();
            if (Is("class")) return ParseClass();
            if (Is("public") || Is("private") || Is("protected") || Is("static") ||
                (Current.Kind == TokenKind.TypeKeyword && Peek().Kind == TokenKind.Identifier &&
                 Peek(2).Kind == TokenKind.LeftParen))
                return ParseMethodDeclaration();
            if (Is("if")) return ParseIf();
            if (Is("while") && Peek().Kind == TokenKind.Keyword && Peek().Text.Equals("select", StringComparison.OrdinalIgnoreCase))
                return ParseSelect();
            if (Is("while")) return ParseWhile();
            if (Is("for")) return ParseFor();
            if (Is("break"))
            {
                var span = CurrentSpan; Advance(); ExpectKind(TokenKind.Semicolon, "';'");
                return new BreakStatement(span);
            }
            if (Is("continue"))
            {
                var span = CurrentSpan; Advance(); ExpectKind(TokenKind.Semicolon, "';'");
                return new ContinueStatement(span);
            }
            if (Is("return"))
            {
                var span = CurrentSpan; Advance();
                Expression? value = Current.Kind == TokenKind.Semicolon ? null : ParseExpression();
                ExpectKind(TokenKind.Semicolon, "';'");
                return new ReturnStatement(value, span);
            }
            if (Is("select")) return ParseSelect();

            // Variable declaration: <type> <name> [= expr] ; (type may be a user-declared class)
            if ((IsTypeToken(Current) || Current.Kind == TokenKind.Identifier) && Peek().Kind == TokenKind.Identifier &&
                (Peek(2).Kind == TokenKind.Semicolon || Peek(2).Kind == TokenKind.Assign))
                return ParseVarDecl();

            // Assignment or expression statement
            var start = CurrentSpan;
            var expr = ParseExpression();
            if (Current.Kind == TokenKind.Assign || IsCompoundAssign(Current.Kind))
            {
                var op = Advance().Text;
                var value = ParseExpression();
                ExpectKind(TokenKind.Semicolon, "';'");
                if (expr is IdentifierExpression id)
                    return new AssignStatement(id.Name, op, value, start);
                if (expr is MemberAccessExpression member)
                    return new MemberAssignStatement(member.Target, member.Member, op, value, start);
                if (expr is IndexAccessExpression index)
                    return new IndexAssignStatement(index.Target, index.Index, value, start);
                _diagnostics.Error("XPP_INVALID_ASSIGNMENT", "Assignment target must be a variable, field or collection element.", start);
                return null;
            }
            ExpectKind(TokenKind.Semicolon, "';'");
            return new ExpressionStatement(expr, start);
        }
        catch (ParseException)
        {
            Synchronize();
            return null;
        }
        finally { Exit(); }
    }

    private static bool IsCompoundAssign(TokenKind kind) =>
        kind is TokenKind.PlusAssign or TokenKind.MinusAssign or TokenKind.StarAssign or TokenKind.SlashAssign;

    private bool IsTypeToken(Token t) =>
        t.Kind == TokenKind.TypeKeyword ||
        (t.Kind == TokenKind.Identifier && XppTypes.TryParse(t.Text, out _));

    private Statement ParseVarDecl(bool consumeSemicolon = true)
    {
        var span = CurrentSpan;
        var type = Advance().Text;
        var name = ExpectKind(TokenKind.Identifier, "variable name").Text;
        Expression? init = MatchKind(TokenKind.Assign) ? ParseExpression() : null;
        if (consumeSemicolon) ExpectKind(TokenKind.Semicolon, "';'");
        return new VarDeclStatement(type, name, init, span);
    }

    private BlockStatement ParseBlock()
    {
        var span = CurrentSpan;
        ExpectKind(TokenKind.LeftBrace, "'{'");
        var list = new List<Statement>();
        while (Current.Kind != TokenKind.RightBrace && Current.Kind != TokenKind.EndOfFile)
        {
            int before = _pos;
            var s = ParseStatement();
            if (s is not null) list.Add(s);
            if (_pos == before) Advance();
        }
        ExpectKind(TokenKind.RightBrace, "'}'");
        return new BlockStatement(list, span);
    }

    private Statement ParseIf()
    {
        var span = CurrentSpan; Advance();
        ExpectKind(TokenKind.LeftParen, "'('");
        var cond = ParseExpression();
        ExpectKind(TokenKind.RightParen, "')'");
        var then = ParseStatement() ?? new BlockStatement(new List<Statement>(), CurrentSpan);
        Statement? otherwise = Is("else") ? (Advance(), ParseStatement()).Item2 : null;
        return new IfStatement(cond, then, otherwise, span);
    }

    private Statement ParseWhile()
    {
        var span = CurrentSpan; Advance();
        ExpectKind(TokenKind.LeftParen, "'('");
        var cond = ParseExpression();
        ExpectKind(TokenKind.RightParen, "')'");
        var body = ParseStatement() ?? new BlockStatement(new List<Statement>(), CurrentSpan);
        return new WhileStatement(cond, body, span);
    }

    private Statement ParseFor()
    {
        var span = CurrentSpan; Advance();
        ExpectKind(TokenKind.LeftParen, "'('");
        Statement? init = Current.Kind == TokenKind.Semicolon ? null : ParseForClause();
        ExpectKind(TokenKind.Semicolon, "';'");
        Expression? cond = Current.Kind == TokenKind.Semicolon ? null : ParseExpression();
        ExpectKind(TokenKind.Semicolon, "';'");
        Statement? step = Current.Kind == TokenKind.RightParen ? null : ParseForClause();
        ExpectKind(TokenKind.RightParen, "')'");
        var body = ParseStatement() ?? new BlockStatement(new List<Statement>(), CurrentSpan);
        return new ForStatement(init, cond, step, body, span);
    }

    private Statement ParseForClause()
    {
        if ((IsTypeToken(Current) || Current.Kind == TokenKind.Identifier) && Peek().Kind == TokenKind.Identifier &&
            (Peek(2).Kind == TokenKind.Assign || Peek(2).Kind == TokenKind.Semicolon))
            return ParseVarDecl(consumeSemicolon: false);
        var start = CurrentSpan;
        var expr = ParseExpression();
        if (Current.Kind == TokenKind.Assign || IsCompoundAssign(Current.Kind))
        {
            var op = Advance().Text;
            var value = ParseExpression();
            if (expr is IdentifierExpression id) return new AssignStatement(id.Name, op, value, start);
            if (expr is MemberAccessExpression m) return new MemberAssignStatement(m.Target, m.Member, op, value, start);
        }
        return new ExpressionStatement(expr, start);
    }

    private MethodDeclaration ParseMethodDeclaration()
    {
        var span = CurrentSpan;
        string visibility = "public";
        bool isStatic = false;
        while (Is("public") || Is("private") || Is("protected") || Is("static"))
        {
            var kw = Advance().Text.ToLowerInvariant();
            if (kw == "static") isStatic = true;
            else visibility = kw;
        }
        string returnType = Is("void") ? Advance().Text : ExpectType();
        string name = ExpectKind(TokenKind.Identifier, "method name").Text;
        ExpectKind(TokenKind.LeftParen, "'('");
        var parameters = new List<Parameter>();
        if (Current.Kind != TokenKind.RightParen)
        {
            do
            {
                var pStart = CurrentSpan;
                var pType = ExpectType();
                var pName = ExpectKind(TokenKind.Identifier, "parameter name").Text;
                parameters.Add(new Parameter(pType, pName, pStart));
            } while (MatchKind(TokenKind.Comma));
        }
        ExpectKind(TokenKind.RightParen, "')'");
        var body = ParseBlock();
        return new MethodDeclaration(isStatic, visibility, returnType, name, parameters, body, span);
    }

    private ClassDeclaration ParseClass()
    {
        var span = CurrentSpan; Advance();
        string name = ExpectKind(TokenKind.Identifier, "class name").Text;
        string? baseClass = Match("extends") ? ExpectKind(TokenKind.Identifier, "base class name").Text : null;
        ExpectKind(TokenKind.LeftBrace, "'{'");
        var members = new List<ClassMember>();
        while (Current.Kind != TokenKind.RightBrace && Current.Kind != TokenKind.EndOfFile)
        {
            int before = _pos;
            var mSpan = CurrentSpan;
            if (MatchKind(TokenKind.Semicolon)) continue;
            string visibility = "public";
            bool isStatic = false;
            while (Is("public") || Is("private") || Is("protected") || Is("static"))
            {
                var kw = Advance().Text.ToLowerInvariant();
                if (kw == "static") isStatic = true;
                else visibility = kw;
            }
            var type = ExpectType();
            var memberToken = Current.Kind == TokenKind.Keyword && Is("new") ? Advance() : ExpectKind(TokenKind.Identifier, "member name");
            var memberName = memberToken.Text;
            if (Current.Kind == TokenKind.LeftParen)
            {
                // Method starting after modifiers
                Advance();
                var parameters = new List<Parameter>();
                if (Current.Kind != TokenKind.RightParen)
                {
                    do
                    {
                        var pStart = CurrentSpan;
                        var pType = ExpectType();
                        var pName = ExpectKind(TokenKind.Identifier, "parameter name").Text;
                        parameters.Add(new Parameter(pType, pName, pStart));
                    } while (MatchKind(TokenKind.Comma));
                }
                ExpectKind(TokenKind.RightParen, "')'");
                var body = ParseBlock();
                members.Add(new MethodMember(new MethodDeclaration(isStatic, visibility, type, memberName, parameters, body, mSpan), mSpan));
            }
            else
            {
                Expression? init = MatchKind(TokenKind.Assign) ? ParseExpression() : null;
                ExpectKind(TokenKind.Semicolon, "';'");
                members.Add(new FieldMember(type, memberName, init, isStatic, visibility, mSpan));
            }
            if (_pos == before) Advance();
        }
        ExpectKind(TokenKind.RightBrace, "'}'");
        return new ClassDeclaration(name, baseClass, members, span);
    }

    private Token ExpectTableToken()
    {
        if (Current.Kind is TokenKind.Identifier or TokenKind.TypeKeyword) return Advance();
        _diagnostics.Error("XPP_EXPECTED_TABLE", $"Expected a table buffer or table name, found '{Display(Current)}'.", CurrentSpan);
        throw new ParseException();
    }

    private string ExpectType()
    {
        if (IsTypeToken(Current) || Current.Kind == TokenKind.Identifier)
            return Advance().Text;
        _diagnostics.Error("XPP_EXPECTED_TYPE", $"Expected a type name, found '{Display(Current)}'.", CurrentSpan);
        throw new ParseException();
    }

    private Statement ParseSelect()
    {
        var span = CurrentSpan;
        bool isWhile = Is("while");
        if (isWhile) Advance();
        Advance(); // select
        bool firstOnly = false;
        int firstOnlyCount = 0;
        bool forUpdate = false;
        while (Is("firstOnly") || Is("firstOnly10") || Is("firstOnly100") || Is("forUpdate") || Is("from"))
        {
            var kw = Advance().Text.ToLowerInvariant();
            if (kw.StartsWith("firstonly", StringComparison.Ordinal))
            {
                firstOnly = true;
                firstOnlyCount = kw switch { "firstonly10" => 10, "firstonly100" => 100, _ => 1 };
            }
            else if (kw == "forupdate") forUpdate = true;
        }
        var tableToken = ExpectTableToken();
        string tableName = tableToken.Text;
        string alias = tableName;
        if (MatchKind(TokenKind.Dot))
            alias = ExpectKind(TokenKind.Identifier, "field or alias").Text;
        // Accept `select cust` where cust is a declared buffer; table name derived during binding/evaluation.

        Expression? where = null;
        var orderBy = new List<(string, bool)>();
        var joins = new List<SelectJoinClause>();

        while (true)
        {
            if (Is("firstOnly") || Is("firstOnly10") || Is("firstOnly100"))
            {
                var kw = Advance().Text.ToLowerInvariant();
                firstOnly = true;
                firstOnlyCount = kw switch { "firstonly10" => 10, "firstonly100" => 100, _ => 1 };
                continue;
            }
            if (Match("where")) { where = ParseExpression(); continue; }
            if (Is("order") && Peek().Text.Equals("by", StringComparison.OrdinalIgnoreCase))
            {
                Advance(); Advance();
                do
                {
                    var field = ParseExpression();
                    bool desc = Match("desc");
                    if (!desc) Match("asc");
                    if (field is MemberAccessExpression m) orderBy.Add((m.Member, desc));
                    else if (field is IdentifierExpression id) orderBy.Add((id.Name, desc));
                    else _diagnostics.Error("XPP_SELECT_ORDER", "Order by expects a table field.", field.Span);
                } while (MatchKind(TokenKind.Comma));
                continue;
            }
            bool notExists = Is("notExists");
            bool exists = Is("exists");
            int save = _pos;
            if (exists || notExists) Advance();
            if (Is("join"))
            {
                Advance();
                bool jForUpdate = false;
                if (Match("forUpdate")) jForUpdate = true;
                var jTable = ExpectTableToken().Text;
                string jAlias = jTable;
                if (MatchKind(TokenKind.Dot)) jAlias = ExpectKind(TokenKind.Identifier, "joined alias").Text;
                Expression? jWhere = Match("where") ? ParseExpression() : null;
                var jSpan = CurrentSpan;
                joins.Add(new SelectJoinClause(exists || notExists, notExists, jTable, jAlias, jWhere, jSpan));
                _ = jForUpdate;
                continue;
            }
            else if (exists || notExists) _pos = save;

            if (Match("forUpdate")) { forUpdate = true; continue; }
            break;
        }

        Statement? body = null;
        if (isWhile)
        {
            body = ParseStatement();
        }
        else
        {
            ExpectKind(TokenKind.Semicolon, "';'");
        }
        return new SelectStatement(tableName, alias, firstOnly, firstOnlyCount, forUpdate, where, orderBy, joins, body, span);
    }

    private Expression ParseExpression() => ParseBinary(1);

    private static int Precedence(Token token)
    {
        if (token.Kind == TokenKind.OrOr) return 1;
        if (token.Kind == TokenKind.AndAnd) return 2;
        if (token.Kind is TokenKind.EqualEqual or TokenKind.NotEqual) return 3;
        if (token.Kind is TokenKind.Less or TokenKind.LessEqual or TokenKind.Greater or TokenKind.GreaterEqual) return 4;
        if (token.Kind is TokenKind.Plus or TokenKind.Minus) return 5;
        if (token.Kind is TokenKind.Star or TokenKind.Slash) return 6;
        if (token.Kind == TokenKind.Keyword && token.Text.Equals("mod", StringComparison.OrdinalIgnoreCase)) return 6;
        return 0;
    }

    private Expression ParseBinary(int minPrecedence)
    {
        try
        {
            Enter();
            var left = ParseUnary();
            var chainLength = 0;
            while (true)
            {
                int prec = Precedence(Current);
                if (prec < minPrecedence) break;
                LimitChain(++chainLength);
                var opToken = Advance();
                string op = opToken.Kind == TokenKind.Keyword ? "mod" : opToken.Text;
                var right = ParseBinary(prec + 1);
                left = new BinaryExpression(op, left, right, new SourceSpan(left.Span.Offset, opToken.Span.Offset + opToken.Span.Length - left.Span.Offset,
                    left.Span.Line, left.Span.Column, right.Span.EndLine, right.Span.EndColumn));
            }
            return left;
        }
        finally { Exit(); }
    }

    private Expression ParseUnary()
    {
        try { Enter(); return ParseUnaryCore(); } finally { Exit(); }
    }

    private Expression ParseUnaryCore()
    {
        if (Current.Kind is TokenKind.Minus or TokenKind.Plus or TokenKind.Bang)
        {
            var span = CurrentSpan;
            var op = Advance().Text;
            return new UnaryExpression(op, ParseUnary(), span);
        }
        if (Current.Kind is TokenKind.PlusPlus or TokenKind.MinusMinus)
        {
            var span = CurrentSpan;
            var op = "pre" + Advance().Text;
            return new UnaryExpression(op, ParseUnary(), span);
        }
        return ParsePostfix();
    }

    private Expression ParsePostfix()
    {
        var expr = ParsePrimary();
        var chainLength = 0;
        while (true)
        {
            if (Current.Kind is TokenKind.PlusPlus or TokenKind.MinusMinus or TokenKind.Dot or TokenKind.LeftParen or TokenKind.LeftBracket)
                LimitChain(++chainLength);
            if (Current.Kind is TokenKind.PlusPlus or TokenKind.MinusMinus)
            {
                var op = "post" + Advance().Text;
                expr = new UnaryExpression(op, expr,
                    new SourceSpan(expr.Span.Offset, CurrentSpan.Offset + CurrentSpan.Length - expr.Span.Offset,
                        expr.Span.Line, expr.Span.Column, CurrentSpan.EndLine, CurrentSpan.EndColumn));
                continue;
            }
            if (MatchKind(TokenKind.Dot))
            {
                var name = ExpectKind(TokenKind.Identifier, "member name");
                expr = new MemberAccessExpression(expr, name.Text,
                    new SourceSpan(expr.Span.Offset, name.Span.Offset + name.Span.Length - expr.Span.Offset,
                        expr.Span.Line, expr.Span.Column, name.Span.EndLine, name.Span.EndColumn));
            }
            else if (MatchKind(TokenKind.LeftParen))
            {
                if (expr is not IdentifierExpression && expr is not MemberAccessExpression)
                {
                    _diagnostics.Error("XPP_INVALID_CALL", "Only named methods and built-in functions can be called.", expr.Span);
                }
                var args = new List<Expression>();
                if (Current.Kind != TokenKind.RightParen)
                {
                    do { args.Add(ParseExpression()); } while (MatchKind(TokenKind.Comma));
                }
                var close = ExpectKind(TokenKind.RightParen, "')'");
                string name = expr switch
                {
                    IdentifierExpression id => id.Name,
                    MemberAccessExpression m => m.Member,
                    _ => string.Empty
                };
                Expression? target = expr is MemberAccessExpression mm ? mm.Target : null;
                expr = new CallExpression(target, name, args,
                    new SourceSpan(expr.Span.Offset, close.Span.Offset + close.Span.Length - expr.Span.Offset,
                        expr.Span.Line, expr.Span.Column, close.Span.EndLine, close.Span.EndColumn));
            }
            else if (MatchKind(TokenKind.LeftBracket))
            {
                var index = ParseExpression();
                var close = ExpectKind(TokenKind.RightBracket, "']'");
                expr = new IndexAccessExpression(expr, index,
                    new SourceSpan(expr.Span.Offset, close.Span.Offset + close.Span.Length - expr.Span.Offset,
                        expr.Span.Line, expr.Span.Column, close.Span.EndLine, close.Span.EndColumn));
            }
            else break;
        }
        return expr;
    }

    private Expression ParsePrimary()
    {
        var t = Current;
        switch (t.Kind)
        {
            case TokenKind.IntLiteral: Advance(); return new LiteralExpression(XppType.Int, t.Value, t.Span);
            case TokenKind.Int64Literal: Advance(); return new LiteralExpression(XppType.Int64, t.Value, t.Span);
            case TokenKind.RealLiteral: Advance(); return new LiteralExpression(XppType.Real, t.Value, t.Span);
            case TokenKind.StringLiteral: Advance(); return new LiteralExpression(XppType.Str, t.Value, t.Span);
            case TokenKind.TrueKeyword:
            case TokenKind.FalseKeyword: Advance(); return new LiteralExpression(XppType.Boolean, t.Value, t.Span);
            case TokenKind.Identifier:
                Advance();
                if (MatchKind(TokenKind.ColonColon))
                {
                    var member = Current.Kind is TokenKind.Identifier or TokenKind.TypeKeyword
                        ? Advance()
                        : ExpectKind(TokenKind.Identifier, "enum or type name");
                    return new IdentifierExpression(t.Text + "::" + member.Text,
                        new SourceSpan(t.Span.Offset, member.Span.Offset + member.Span.Length - t.Span.Offset,
                            t.Span.Line, t.Span.Column, member.Span.EndLine, member.Span.EndColumn));
                }
                return new IdentifierExpression(t.Text, t.Span);
            case TokenKind.LeftParen:
                Advance();
                var inner = ParseExpression();
                ExpectKind(TokenKind.RightParen, "')'");
                return inner;
            case TokenKind.LeftBracket:
                Advance();
                var items = new List<Expression>();
                if (Current.Kind != TokenKind.RightBracket)
                {
                    do { items.Add(ParseExpression()); } while (MatchKind(TokenKind.Comma));
                }
                var end = ExpectKind(TokenKind.RightBracket, "']'");
                return new ContainerExpression(items, new SourceSpan(t.Span.Offset, end.Span.Offset + end.Span.Length - t.Span.Offset,
                    t.Span.Line, t.Span.Column, end.Span.EndLine, end.Span.EndColumn));
            case TokenKind.Keyword when t.Text.Equals("new", StringComparison.OrdinalIgnoreCase):
            {
                Advance();
                var type = ExpectType();
                ExpectKind(TokenKind.LeftParen, "'('");
                var args = new List<Expression>();
                if (Current.Kind != TokenKind.RightParen)
                {
                    do { args.Add(ParseExpression()); } while (MatchKind(TokenKind.Comma));
                }
                var close = ExpectKind(TokenKind.RightParen, "')'");
                return new NewExpression(type, args,
                    new SourceSpan(t.Span.Offset, close.Span.Offset + close.Span.Length - t.Span.Offset,
                        t.Span.Line, t.Span.Column, close.Span.EndLine, close.Span.EndColumn));
            }
            case TokenKind.Keyword when t.Text.Equals("this", StringComparison.OrdinalIgnoreCase) ||
                                        t.Text.Equals("super", StringComparison.OrdinalIgnoreCase):
                Advance(); return new IdentifierExpression(t.Text, t.Span);
            default:
                _diagnostics.Error("XPP_EXPECTED_EXPRESSION", $"Expected an expression, found '{Display(t)}'.", t.Span);
                throw new ParseException();
        }
    }
}

internal sealed class ParseException : Exception;
