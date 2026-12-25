using System.Text.Json;
using Xunit;
using XppLab.Interpreter;

namespace XppLab.Interpreter.Tests;

public class InterpreterTests
{
    private static RunResult Run(string code, RunOptions? options = null) => XppRunner.Run(code, options);

    [Fact]
    public void FirstVariable_AndArithmetic()
    {
        var r = Run("""
            int quantity = 10;
            int total = quantity * 3 + 2;
            info(total);
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "32" }, r.Output);
        Assert.Equal("int = 10", r.FinalVariables["quantity"]);
        Assert.True(r.Trace.Count >= 3);
    }

    [Fact]
    public void ModuloIntegerDivision_AndReal()
    {
        var r = Run("""
            int remainder = 17 mod 5;
            int quotient = 17 / 5;
            real price = 12.50;
            real total = price * 2;
            info(remainder);
            info(quotient);
            info(total);
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "2", "3", "25.00" }, r.Output);
    }

    [Fact]
    public void StringConversions_AndShortCircuit()
    {
        var r = Run("""
            str label = strFmt("Order %1: %2", "SO-1", int2Str(42));
            info(label);
            int x = 0;
            boolean guarded = x != 0 && (10 / x > 1);
            info(guarded);
            info(subStr("Dynamics", 1, 3));
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "Order SO-1: 42", "false", "Dyn" }, r.Output);
    }

    [Fact]
    public void IfElse_While_For_BreakContinue()
    {
        var r = Run("""
            int sum = 0;
            for (int i = 1; i <= 10; i++)
            {
                if (i mod 2 == 0) { continue; }
                if (i > 7) { break; }
                sum += i;
            }
            info(sum);
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "16" }, r.Output);
    }

    [Fact]
    public void Methods_Recursion_AndScope()
    {
        var r = Run("""
            static int factorial(int n)
            {
                if (n <= 1) { return 1; }
                return n * factorial(n - 1);
            }
            info(factorial(5));
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "120" }, r.Output);
    }

    [Fact]
    public void Classes_Fields_Inheritance_AndSuper()
    {
        var r = Run("""
            class Document
            {
                str title;
                public void new(str t) { title = t; }
                public str describe() { return title; }
            }
            class Invoice extends Document
            {
                real amount;
                public void new(str t, real a)
                {
                    super(t);
                    amount = a;
                }
                public str describe() { return this.title + ":" + int2Str(amount); }
            }
            Invoice inv = new Invoice("INV-1", 250);
            info(inv.describe());
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "INV-1:250" }, r.Output);
    }

    [Fact]
    public void Containers_Lists_Maps_Sets()
    {
        var r = Run("""
            container c = ["A", "B", "C"];
            info(conLen(c));
            info(conPeek(c, 2));
            List numbers = new List(Types::Integer);
            numbers.addEnd(4);
            numbers.addEnd(9);
            info(numbers.count());
            Map stock = new Map(Types::String, Types::Integer);
            stock.insert("ITEM-A", 12);
            info(stock.lookup("ITEM-A"));
            Set unique = new Set(Types::String);
            unique.add("A");
            unique.add("A");
            info(unique.count());
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "3", "B", "2", "12", "1" }, r.Output);
    }

    [Fact]
    public void Select_CompanyScope_AndOrder()
    {
        var r = Run("""
            CustTable cust;
            select cust where cust.CustGroup == "10" order by cust.AccountNum desc;
            info(cust.AccountNum);
            info(cust.CreditMax);
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "1002", "12000" }, r.Output);
    }

    [Fact]
    public void WhileSelect_Join_AndExistsJoin()
    {
        var r = Run("""
            CustTable cust;
            SalesTable sales;
            while select cust where cust.CustGroup == "10"
                exists join sales where sales.CustAccount == cust.AccountNum && sales.SalesStatus == "Open"
            {
                info(cust.AccountNum);
            }
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "1001", "1002" }, r.Output);
    }

    [Fact]
    public void ChangeCompany_IsolatesRows()
    {
        var r = Run("""
            changeCompany("CEEU");
            CustTable cust;
            while select cust { info(cust.AccountNum); }
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "2001", "2002" }, r.Output);
    }

    [Fact]
    public void Transactions_RollbackOnAbort()
    {
        var r = Run("""
            ttsBegin();
            CustTable cust;
            cust.AccountNum = "9999";
            cust.CustGroup = "40";
            cust.CreditMax = 500;
            cust.insert();
            ttsAbort();
            select cust where cust.AccountNum == "9999" firstOnly;
            info(cust.AccountNum);
            """);
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "" }, r.Output);
    }

    [Fact]
    public void InfiniteLoop_TerminatesWithinBudget()
    {
        var r = Run("while (true) { int x = 1; }", new RunOptions(WallClock: TimeSpan.FromMilliseconds(200)));
        Assert.False(r.Success);
        Assert.Contains(r.Diagnostics, d => d.Code is "XPP_BUDGET_EXCEEDED" or "XPP_TIMEOUT");
    }

    [Fact]
    public void MalformedInput_ProducesSpanDiagnostics()
    {
        var r = Run("int x = ;\ninfo(x);");
        Assert.False(r.Success);
        Assert.Contains(r.Diagnostics, d => d.Span.Line == 1 && d.Span.Column > 0);
    }

    [Fact]
    public void DivisionByZero_AndOverflow_AreDiagnosed()
    {
        var div = Run("int x = 10 / 0;");
        Assert.False(div.Success);
        Assert.Contains(div.Diagnostics, d => d.Code == "XPP_DIVISION_BY_ZERO");

        var ovf = Run("int x = 2147483647 + 1;");
        Assert.False(ovf.Success);
        Assert.Contains(ovf.Diagnostics, d => d.Code == "XPP_OVERFLOW");
    }

    [Fact]
    public void UnknownBuiltin_IsRejected()
    {
        var r = Run("info(System.IO.File.ReadAllText(\"secret\"));");
        Assert.False(r.Success);
        Assert.Contains(r.Diagnostics, d => d.Code is "XPP_EXPECTED_EXPRESSION" or "XPP_UNKNOWN_BUILTIN" or "XPP_UNDECLARED_VARIABLE" or "XPP_EXPECTED_TYPE");
    }

    [Fact]
    public void Grader_ChecksOutput_Ast_AndHiddenCases()
    {
        var cases = new[]
        {
            new TestCaseSpec("public", "{}", """{"ast":{"declaresVariable":{"name":"quantity","type":"int","value":10}}}""", 1),
            new TestCaseSpec("hidden", """{"assertCode":"int expected = quantity + 5;"}""", """{"finalVariables":{"expected":"int = 15"}}""", 2)
        };
        var pass = Grader.GradeCode("int quantity = 10;", cases);
        Assert.True(pass.Passed);
        Assert.Equal(1, pass.PublicPassed);
        Assert.Equal(1, pass.HiddenPassed);

        var fail = Grader.GradeCode("int quantity = 9;", cases);
        Assert.False(fail.Passed);
        Assert.False(fail.PublicResults.All(x => x.Passed));
    }

    [Fact]
    public void CaseInsensitiveKeywords_AndStringEquality()
    {
        var r = Run("INT count = 3; IF (count == 3) { INFO(\"MATCH\"); }");
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Equal(new[] { "MATCH" }, r.Output);
    }

    [Fact]
    public void TypedAssignment_RejectsRealToInt()
    {
        var r = Run("int count = 2.5;");
        Assert.False(r.Success);
        Assert.Contains(r.Diagnostics, d => d.Code == "XPP_TYPE");
    }

    [Fact]
    public void Trace_ContainsVariableSnapshots()
    {
        var r = Run("int a = 2;\na += 3;\ninfo(a);");
        Assert.True(r.Success, string.Join("; ", r.Diagnostics));
        Assert.Contains(r.Trace, f => f.Variables.TryGetValue("a", out var v) && v.Contains("5"));
    }

    [Fact]
    public void ExcessiveUnaryAndBinaryChainsAreRejected()
    {
        foreach (var code in new[] {
            "info(" + string.Concat(Enumerable.Repeat("!", 200)) + "true);",
            "info(" + string.Join("+", Enumerable.Repeat("1", 200)) + ");"
        })
        {
            var result = XppRunner.Run(code);
            Assert.False(result.Success);
            Assert.Contains(result.Diagnostics, d => d.Code == "XPP_NESTING_LIMIT");
        }
    }

    [Fact]
    public void WrongAnswersNeverExposeCorrectValueAndEmptyCasesFail()
    {
        var wrong = Grader.GradeAnswer("multiple-choice", "wrong", """{"answer":"right"}""");
        Assert.False(wrong.Passed);
        Assert.Null(wrong.Expected);
        var order = Grader.GradeAnswer("reorder", "1|2", """{"orderedSequence":["2","1"]}""");
        Assert.False(order.Passed);
        Assert.Null(order.Expected);
        Assert.False(Grader.GradeCode("info(1);", Array.Empty<TestCaseSpec>()).Passed);
    }
}
