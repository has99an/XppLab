# XppLab educational X++ support matrix

XppLab runs a **deterministic educational subset** of X++ implemented as a lexer, parser, static binder and tree-walking evaluator in `XppLab.Interpreter`. It is **not** the official X++ compiler, does not execute .NET or CLR calls, and must not be presented as full D365 F&O compatibility. No user code is translated into host code, compiled, evaluated with `eval`, or given filesystem, network, process or reflection access.

## Verified by automated golden tests (`XppLab.Interpreter.Tests`)

| Feature | Supported syntax / behavior | Verification status |
|---|---|---|
| Case-insensitive keywords and identifiers | `INT`, `if`, `INFO`, `mod` | Tested in interpreter |
| Comments | `// line`, `/* block */` (unterminated diagnosed) | Tested |
| Primitives | `int` (32-bit checked), `int64` (`L` suffix), `real` (decimal), `str` (`"..."`, `'...'`), `boolean` | Tested |
| Declarations / assignment | `int x = 10;`, `=`, `+=`, `-=`, `*=`, `/=`, `++`, `--` | Tested |
| Operators | `+ - * / mod`, unary `- + !`, `== != < <= > >=`, `&&`, `||` (short circuit) | Tested |
| Control flow | `if`/`else`, `while`, `for`, `break`, `continue`, `return`, nested blocks | Tested |
| Methods | `static int f(int n) { return ...; }`, recursion with call-depth cap | Tested |
| Classes | `class Name`, fields, constructor `new(...)`, `this`, `new Name(...)`, `extends`, `super(...)` | Tested |
| Containers | `[...]` literal, 1-based `conPeek`/`conLen`/`conIns`/`conDel` | Tested |
| Collections | `List`, `Map`, `Set` with `Types::*` arguments and documented methods | Tested |
| Built-ins (allowlist) | `info`, `int2Str`, `int642Str`, `real2Str`, `num2Str`, `str2Int`, `str2Int64`, `any2Str`, `strFmt` (`%1..%9`), `strLen`, `subStr` (1-based), `strReplace`, `abs`, `min`, `max`, `changeCompany`, `curCompany`, `ttsBegin`, `ttsCommit`, `ttsAbort` | Tested |
| Sandbox select | `select`/`while select` with `where`, `order by asc/desc`, `firstOnly`/`firstOnly10`/`firstOnly100`, `forUpdate`, `join`, `exists join`, `notExists join` | Tested |
| Sandbox CRUD & transactions | `insert()`, `update()`, `delete()` on table buffers, `ttsBegin`/`ttsCommit`/`ttsAbort` per-run copy-on-write snapshot | Tested |
| Company scoping | Default `USMF`; fictional `CEEU`; `changeCompany()` | Tested |
| Semantic rules | Case-insensitive string equality, declarations before use, checked overflow, division by zero, widening int→int64→real, rejection of real→int | Tested |
| Execution budgets | 16 KiB code, 64 KiB output, 1,000 trace frames, 100,000 steps, 64 call depth, 10,000 collection items, 2 s wall clock (configurable) | Tested (infinite loop and overflow tests) |

## Behavioral notes and deliberate educational simplifications

- **Select-only keywords** (`order`, `by`, `asc`, `desc`, `join`, `exists`, `notExists`, `firstOnly`, `firstOnly10`, `firstOnly100`, `forUpdate`) are contextual: they are recognized only inside a `select`/`while select` clause, so identifiers such as a class named `Order` and collection members such as `set.exists(...)` remain valid.
- `Types::*` enum tokens also accept type names such as `Types::Container` in collection constructors.
- **Top-level statements and standalone `static` methods** are educational shorthand so beginners can run short snippets without a full AOT class/project. Real F&O requires an AOT class or form method.
- **String comparisons** (`==`, `<`, `order by`) are case-insensitive, matching documented X++ string comparison behavior.
- **Integer division** truncates toward zero; `mod` is the X++ keyword for remainder.
- **Table buffers** are initialized with default field values (0, 0.0, empty string, current company) on declaration. `select` binds matching fixture rows to the declared buffer variable.
- **`insert()`/`update()`/`delete()`** operate on the mutable per-run copy of the fictional fixture, scoped to the active company. Rows are never persisted between runs; transactions roll back via snapshot restore.
- **Company scoping** is enforced on all fixture reads and writes by `DataAreaId`.
- Diagnostics include `XPP_*` codes and 1-based line/column spans.

## Unsupported / unverified (do not present as executable)

- CLR/.NET interop, `System.*`, `BinData`, `File`, `COM`, SQL pass-through, `executeQuery`, `RunBase`, `SysOperation` framework runtime.
- `switch`, `try`/`catch`/`throw`, `new` on AOT objects, delegates, event handlers, Chain of Command and `next`, queries (`Query`/`QueryRun`), forms, reports, data entities, EDTs, enums beyond `Types::*` constructor tokens.
- `select` aggregates (`sum`, `avg`, `count`), `group by`, `having`, `outer join`, `index hint`, `forUpdate` locking semantics, actual SQL generation, actual concurrency/transaction isolation.
- Inheritance beyond single-class `extends` with `super(...)` constructor calls; virtual dispatch / `override` resolution is **not** implemented (methods resolve to the runtime object's class only).
- Arrays (`int[]`), `anytype`, `date`, `utcDateTime`, `guid`, `enum` variables, pointers, macros (`#define`), attributes, `final`/`abstract`, interfaces.

Modules 9–12 (F&O development, advanced X++, professional practice, capstones) use design, reading, prediction and multiple-choice tasks for unsupported runtime features. These are explicitly labelled as **design / reading** exercises and are graded deterministically by answers, not by claiming execution in the interpreter.

Semantics marked "Tested" are verified against our golden tests; they have **not** been validated against a licensed Microsoft Dynamics 365 F&O runtime in this environment. Where a difference is discovered against authoritative documentation or an actual F&O environment, update this matrix and the golden tests before publishing affected content.
