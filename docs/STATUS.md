# Status

## M2 interpreter (verified 2026-12-24)

- Established .NET 10 solution `backend/XppLab.slnx` with projects `XppLab.Interpreter`, `XppLab.Infrastructure`, `XppLab.Api`, `XppLab.Interpreter.Tests`, `XppLab.Api.IntegrationTests`.
- Implemented `XppLab.Interpreter`: `Lexer`, `Parser` (recursive descent + precedence climbing), AST records, `Binder`, `Evaluator`, `RuntimeValue`/`Scope`/`ObjectScope`, `ExecutionBudget`, `TraceCollector`, allowlisted `Builtins`, fictional `SandboxFixtures`/`SandboxDatabase`, `XppRunner`, deterministic `Grader`.
- `dotnet test backend/tests/XppLab.Interpreter.Tests/XppLab.Interpreter.Tests.csproj` — **20/20 passed** (arithmetic, control flow, methods/recursion, classes/inheritance/super, containers/List/Map/Set, select/joins/company scoping, transactions/rollback, infinite loop budget, malformed input spans, overflow, division by zero, unknown builtins, AST assertions, trace snapshots).
- `docs/XPP-SUPPORT.md` documents verified features, educational simplifications and unsupported/unverified constructs.
- Pending: M0 frontend shell/build, M1 Identity + EF Core + migrations + API + content seed, M3–M7 remaining features/content/tests/deployment.
