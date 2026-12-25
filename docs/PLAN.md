# Engineering roadmap

1. Foundation: responsive editorial workspace, light/dark/system themes, Monaco, API and first lesson.
2. Persistence: PostgreSQL, EF Core migrations, ASP.NET Identity, lesson versions, exercises, attempts, progress and skill mastery. Never expose hidden tests to clients.
3. Educational X++ interpreter: lexer, parser, AST, typed values, expressions, conditions, loops, methods, classes and collections. Bound steps, memory, output and execution time; no host filesystem, network or arbitrary code execution. Validate semantics against official X++ in a licensed environment.
4. Curriculum: fundamentals, control flow, loops, methods, OOP, collections, database programming, business logic, F&O development, advanced X++, professional development and projects. Author original versioned content, examples, hints and tests; review before publishing.
5. Simulated F&O: fictional customers, sales orders, inventory and table buffers; clearly label differences from real F&O.
6. Adaptive learning: skill mastery, spaced repetition, independent practice and debugging traces.
7. Optional AI tutor: server-side API key, rate limits, progressive hints, no automatic solution by default; deterministic grading remains authoritative.
8. Production: unit/integration/browser tests, accessibility, CI, deployment, observability and backups.

Current implementation: see STATUS.md for measured verification and QUALITY-REVIEW.md for release gates. The educational interpreter and PostgreSQL-backed learning workspace are implemented; production hosting and licensed X++ validation remain separate milestones.
