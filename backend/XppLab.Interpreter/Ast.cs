namespace XppLab.Interpreter;

public abstract record AstNode(SourceSpan Span);

public abstract record Statement(SourceSpan Span) : AstNode(Span);
public abstract record Expression(SourceSpan Span) : AstNode(Span);

public sealed record ProgramNode(List<Statement> Statements, SourceSpan Span) : AstNode(Span);

// Statements
public sealed record VarDeclStatement(string TypeName, string Name, Expression? Initializer, SourceSpan Span) : Statement(Span);
public sealed record AssignStatement(string Name, string Operator, Expression Value, SourceSpan Span) : Statement(Span);
public sealed record MemberAssignStatement(Expression Target, string Member, string Operator, Expression Value, SourceSpan Span) : Statement(Span);
public sealed record IndexAssignStatement(Expression Target, Expression Index, Expression Value, SourceSpan Span) : Statement(Span);
public sealed record ExpressionStatement(Expression Expression, SourceSpan Span) : Statement(Span);
public sealed record BlockStatement(List<Statement> Statements, SourceSpan Span) : Statement(Span);
public sealed record IfStatement(Expression Condition, Statement Then, Statement? Else, SourceSpan Span) : Statement(Span);
public sealed record WhileStatement(Expression Condition, Statement Body, SourceSpan Span) : Statement(Span);
public sealed record ForStatement(Statement? Initializer, Expression? Condition, Statement? Step, Statement Body, SourceSpan Span) : Statement(Span);
public sealed record BreakStatement(SourceSpan Span) : Statement(Span);
public sealed record ContinueStatement(SourceSpan Span) : Statement(Span);
public sealed record ReturnStatement(Expression? Value, SourceSpan Span) : Statement(Span);
public sealed record ClassDeclaration(string Name, string? BaseClass, List<ClassMember> Members, SourceSpan Span) : Statement(Span);
public sealed record MethodDeclaration(bool IsStatic, string Visibility, string ReturnType, string Name,
    List<Parameter> Parameters, BlockStatement Body, SourceSpan Span) : Statement(Span);

public abstract record ClassMember(SourceSpan Span);
public sealed record FieldMember(string TypeName, string Name, Expression? Initializer, bool IsStatic, string Visibility, SourceSpan Span) : ClassMember(Span);
public sealed record MethodMember(MethodDeclaration Method, SourceSpan Span) : ClassMember(Span);
public sealed record Parameter(string TypeName, string Name, SourceSpan Span);

// Database statements
public sealed record SelectJoinClause(bool IsExists, bool IsNotExists, string TableName, string Alias,
    Expression? Condition, SourceSpan Span);
public sealed record SelectStatement(
    string TableName,
    string Alias,
    bool FirstOnly,
    int FirstOnlyCount,
    bool ForUpdate,
    Expression? Where,
    List<(string Field, bool Descending)> OrderBy,
    List<SelectJoinClause> Joins,
    Statement? Body, // while select body
    SourceSpan Span) : Statement(Span);

// Expressions
public sealed record LiteralExpression(XppType Type, object? Value, SourceSpan Span) : Expression(Span);
public sealed record IdentifierExpression(string Name, SourceSpan Span) : Expression(Span);
public sealed record UnaryExpression(string Operator, Expression Operand, SourceSpan Span) : Expression(Span);
public sealed record BinaryExpression(string Operator, Expression Left, Expression Right, SourceSpan Span) : Expression(Span);
public sealed record CallExpression(Expression? Target, string Name, List<Expression> Arguments, SourceSpan Span) : Expression(Span);
public sealed record MemberAccessExpression(Expression Target, string Member, SourceSpan Span) : Expression(Span);
public sealed record IndexAccessExpression(Expression Target, Expression Index, SourceSpan Span) : Expression(Span);
public sealed record NewExpression(string TypeName, List<Expression> Arguments, SourceSpan Span) : Expression(Span);
public sealed record ContainerExpression(List<Expression> Items, SourceSpan Span) : Expression(Span);

public enum XppType { Int, Int64, Real, Str, Boolean, Void, Container, Object, TableBuffer, Collection }

public static class XppTypes
{
    public static bool TryParse(string name, out XppType type)
    {
        switch (name.ToLowerInvariant())
        {
            case "int": type = XppType.Int; return true;
            case "int64": type = XppType.Int64; return true;
            case "real": type = XppType.Real; return true;
            case "str": type = XppType.Str; return true;
            case "boolean": type = XppType.Boolean; return true;
            case "void": type = XppType.Void; return true;
            case "container": type = XppType.Container; return true;
            default: type = XppType.Object; return false;
        }
    }

    public static string Display(XppType type) => type switch
    {
        XppType.Int => "int",
        XppType.Int64 => "int64",
        XppType.Real => "real",
        XppType.Str => "str",
        XppType.Boolean => "boolean",
        XppType.Void => "void",
        XppType.Container => "container",
        XppType.Object => "object",
        XppType.TableBuffer => "table buffer",
        XppType.Collection => "collection",
        _ => "unknown"
    };
}
