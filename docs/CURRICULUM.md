# Curriculum authoring specification
English, original material, gradual difficulty. Every module begins with prerequisites and objectives and ends with an unseen challenge. Each lesson has stable slug, order, skills, prerequisites, estimated minutes, theory, example, exercise IDs, hints, reference and compatibility status. Each code exercise has starter code, prompt, reference solution, public and hidden deterministic tests, edge cases and misconception feedback. Keep solutions server-side. Validate JSON schema and run all reference solutions in CI; verify actual X++ semantics against authoritative documentation/licensed environment before publishing. Do not copy proprietary course content.
## Module sequence
1. Foundations: statements, comments, int, int64, real, str, boolean, initialization, assignment, arithmetic, precedence, conversion, info, debugging syntax. Project: invoice totals.
2. Control flow: comparisons, logical operators, short circuit, if/else, nested conditions, switch when supported. Project: discount eligibility.
3. Loops: while, for, counters, accumulators, break/continue, nested loops, off-by-one, termination. Project: stock count.
4. Methods: parameters, return, scope, decomposition, validation, static methods. Project: pricing functions.
5. OOP: classes, fields, constructors, access, instance/static, inheritance, polymorphism, interfaces when supported. Project: order model.
6. Collections: arrays, containers, List, Map, Set, iteration, lookup, duplicates, aggregation. Project: inventory summary.
7. Database: table buffers, select, where, firstOnly, while select, order, joins, exists join, company scope, CRUD, forUpdate, transactions. Project: customer balance report.
8. Business logic: validation, monetary calculations, state transitions, error handling, separation of concerns. Project: sales order validation.
9. F&O development: AOT, models, packages, tables, EDTs, enums, forms, data entities, extensions. Design and reading tasks where runtime unavailable.
10. Advanced X++: CoC, next semantics, event handlers, delegates, SysOperation, batch, query performance, concurrency. Clearly distinguish simulated vs real runtime.
11. Professional practice: debugging, code review, refactoring, tests, naming, security, performance, CI/CD and ticket workflow.
12. Capstones: customer credit validation, sales order processing, inventory reconciliation, batch design and integration mapping. Milestones, acceptance tests and review rubric.
## First release content
Publish foundations first: at least 12 distinct lessons, each with example, prediction, guided and independent exercise; add mixed review and invoice challenge. Do not publish unsupported executable tasks. Expand module by module to 250–400 lessons and 500+ exercises only after review. Difficulty beginner/intermediate/advanced based on prerequisite count and reasoning complexity, not code length.
## Example seed
Lesson foundations/first-variable: objective declare and initialize int. Example int age = 27; task declare quantity initialized to 10. AST assertion variable quantity has type int and value 10; accept whitespace/comments; reject wrong type/name/value and syntax errors. Hints: what type stores whole numbers? declaration pattern; partial int quantity = ...; full solution only final level. Next independent variant declares stockCount initialized to 25. Mark snippet execution as educational, not complete runnable F&O class.
