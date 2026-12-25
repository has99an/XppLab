# Status

## M2 interpreter (verified 2026-12-24)

- Established .NET 10 solution `backend/XppLab.slnx` with projects `XppLab.Interpreter`, `XppLab.Infrastructure`, `XppLab.Api`, `XppLab.Interpreter.Tests`, `XppLab.Api.IntegrationTests`.
- Implemented `XppLab.Interpreter`: `Lexer`, `Parser` (recursive descent + precedence climbing), AST records, `Binder`, `Evaluator`, `RuntimeValue`/`Scope`/`ObjectScope`, `ExecutionBudget`, `TraceCollector`, allowlisted `Builtins`, fictional `SandboxFixtures`/`SandboxDatabase`, `XppRunner`, deterministic `Grader`.
- `dotnet test backend/tests/XppLab.Interpreter.Tests/XppLab.Interpreter.Tests.csproj` — **20/20 passed** (arithmetic, control flow, methods/recursion, classes/inheritance/super, containers/List/Map/Set, select/joins/company scoping, transactions/rollback, infinite loop budget, malformed input spans, overflow, division by zero, unknown builtins, AST assertions, trace snapshots).
- `docs/XPP-SUPPORT.md` documents verified features, educational simplifications and unsupported/unverified constructs.
- Pending: M0 frontend shell/build, M1 Identity + EF Core + migrations + API + content seed, M3–M7 remaining features/content/tests/deployment.

## Content pipeline and interpreter refinements (verified 2026-12-25)

- Added reproducible content generation: `node tools/generate-content.mjs` emits `backend/XppLab.Infrastructure/Seed/Data/content.draft.json`; `dotnet run --project tools/XppLab.ContentTool -- finalize <draft> <content.json>` computes predict answers with `XppRunner`, derives expected output/final variables from reference solutions and validates every solution with the deterministic `Grader` before writing `content.json`.
- Generated versioned seed content (version `1.0.0`): 12 modules, 37 skills, 263 lessons, 789 exercises (384 code, 71 multiple-choice, 192 predict), 4 capstone projects, 53 reference entries; all 789 exercises pass deterministic validation (597 deterministic answer/solution cases plus 192 predictions computed by `XppRunner`).
- Made select-only keywords (`order`, `by`, `asc`, `desc`, `join`, `exists`, `notExists`, `firstOnly`, `firstOnly10`, `firstOnly100`, `forUpdate`) contextual in the lexer, so identifiers such as a class named `Order` and collection members such as `set.exists(...)` remain valid; `Types::*` enum tokens also accept type names such as `Types::Container`.
- Added EF Core entity/model definitions in `backend/XppLab.Infrastructure` (`AppDbContext`, entities for Identity user, preferences, modules/skills/lessons/versions/exercises/tests/hints, attempts, drafts, progress, mastery, reviews, projects, milestones, submissions, sandbox datasets, tutor sessions/messages, reference entries) and cleaned the last `Grader.cs` nullable warning.
- Verification: `dotnet build backend/XppLab.slnx --nologo` — success, 0 warnings; `dotnet test backend/tests/XppLab.Interpreter.Tests/XppLab.Interpreter.Tests.csproj --nologo` — **20/20 passed**; content finalize — **789 exercises validated, 0 failures**; regeneration is byte-identical (sha256 `2d4b961c...f56d22e65aca37f`).
- `docs/XPP-SUPPORT.md` documents the contextual keyword behavior.

## Full-stack learning workspace and remediation (2026-12-25)

- API and PostgreSQL: Identity cookie auth and antiforgery, seeded curriculum, explicit public DTOs, attempts, draft revisions, server-side hint records (new EF migration), lesson completion, mastery, spaced review, project submissions and account export/deletion.
- UI: dashboard, syllabus/module/lesson, five interactive exercise types, filtered practice and independent challenges, playground, fictional F&O sandbox, projects with milestone submissions/history, progress, reference, account/settings and contextual rule-based guide. Self-hosted Monaco X++ syntax, real diagnostics and trace, lazy-loaded editor, light/dark/system themes, responsive layout.
- Content: 12 modules, 37 skills, 263 lessons, 789 exercises (384 code, 192 predict, 71 multiple-choice, 71 fill, 71 reorder), 4 projects and 53 reference entries. Reproducible finalization validates every exercise and now checks MC distractors.
- Passed .NET 10 build and **22/22 interpreter tests** plus **14/14 PostgreSQL API integration tests**. Frontend typecheck/production build passed; Monaco remains a substantial lazy-loaded chunk.
- Local Docker Compose, source lockfile, CI and browser test source added. See QUALITY-REVIEW.md for known content, runtime, privacy and production release gates.

## Optional providers and environment verification

- Optional OpenAI Responses API tutor, with explicit learner opt-in, bounded context/output, provider timeout and local fallback; mock HTTP handler verifies request/response contract without credentials.
- Optional SMTP password reset, one-hour Identity token, generic request response and recovery forms. Verified password reset against PostgreSQL Identity; live mail/API delivery not tested without credentials.
- Added a persistent, optional plain-text editor mode for accessibility/lower resource use; Monaco remains the default.
- **22/22 interpreter tests** and **17/17 API/provider tests** passed locally. Latest Vite production build passed. GitHub Actions CI for the initial full-stack commit passed.
- Browser launch, register and lesson navigation verified locally against real PostgreSQL and API. The available serverless Chromium binary has crashed during native editor interaction; full browser test is included in GitHub CI for standard Chromium. This is not a claim of passing all browser end-to-end checks.

## Browser and dependency follow-up

- Local full browser smoke passed with the plain-text editor and DOM input (serverless Chromium workaround), using real API and PostgreSQL: register, run, trace, grade, persisted passed status after reload, dark/light theme, and mobile navigation.
- GitHub CI on the optional-provider commit passed the .NET build, all 39 tests, reproducible content generation and frontend build. Browser installation was blocked by the ubuntu-latest image advancing to 26.04, which the pinned Playwright does not support. CI now pins Ubuntu 24.04 for supported standard Chromium.
- Bundle a self-hosted monospace font so code, trace and output remain visible even on systems without a local monospace font. Update Vite to the npm-audit recommended patched 7.x release.
- After upgrading Vite from 7.0.0 to 7.3.8, `npm audit` reported **0 vulnerabilities**. CI now runs the dependency audit alongside builds and tests.
