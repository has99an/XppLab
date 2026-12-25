# Code and product quality review — 2026-12-25

## Findings and remediations

| Severity | Original issue | Change |
| --- | --- | --- |
| High | Exercise detail exposed database test assertions, and hints/answers could expose correct results. | Allowlisted DTO; no hidden cases, solution or hint bodies in exercise detail. Correct MC choice asserted; shuffled order retained; hidden runtime diagnostics excluded. |
| High | Multiple-choice assertion accepted an answer set including distractors. | Store one correct assertion, display options separately, verify every distractor is rejected in content finalization. |
| High | Check flow could record a lesson complete after a single exercise, and clients supplied their own hint counts. | Calculate completion from all mandatory exercises; record hint levels server-side with migration; award independent mastery only once per distinct task. |
| High | Cookie auth configuration and login response were incorrect; mutation requests lacked CSRF validation. | Use Identity application cookie, antiforgery header, lockout, request limits, rate-limited entry points, and secure cookies outside Development. |
| High | Recursive parser could proceed after the nesting cap and deep expression chains were insufficiently limited. | Abort parsing on limits; cap binary/postfix chains; add regression tests. Skip trace snapshots when not requested. |
| Medium | Seed startup used an invalid service lifetime and incomplete update behavior. | Scoped migrations/seed, stable keys, serialized seed transaction and corrections to existing exercises. |
| Medium | Repeated or conflicting requests could double-count attempts and overwrite drafts. | Learner-scoped advisory transaction locks, idempotency collision detection and draft revision conflict handling. |
| Medium | Account export returned mostly IDs, and deletion ignored errors. | Include owned learning data, preferences, submissions and recorded hint history; check deletion result. |
| Medium | Frontend was a single prototype with no complete learning journey. | Real API-backed navigation and workspace, self-hosted X++ Monaco, theme preferences, progress, practice, project history, reference, settings, sandbox and guest usage. |
| Medium | Generated multiple-choice/reordering tasks had exposed answer order and some coding tasks were underspecified. | Deterministic rotation, public output/variable contracts, align simple alternate input values with objectives, more explicit beginner declaration starters. |

## Remaining work / release gates

- **Licensed X++ validation:** interpreter and content tests verify the educational engine against its own reference solutions. They are not independent validation against D365 F&O. Unsupported syntax must remain labeled; compare golden cases with a licensed F&O environment.
- **Editorial review:** many generated exercises share templates and some variants require manual prompt review. Not all hidden cases vary the input; some project milestones assert output only and can be hard-coded. Improve behavioral/AST assertions and add genuinely varied edge cases, unit-style method challenges and independently reviewed lesson explanations. The current public repo contains source curriculum and answers, so hidden tests are hidden from the normal UI, not secret from someone reading the source.
- **Architecture:** versioned lesson model exists, but content updates to published exercise rows are a migration strategy for the current initial curriculum, not immutable historical exercise versioning. Introduce release versioning before multiple public content releases. Large catalog and account exports need pagination/streaming at scale. Split main frontend components into feature modules further as the app grows.
- **Security and operations:** public execution needs independent process/container isolation, resource limits, rate-limit strategy across replicas, persistent protected Identity keys, HTTPS and verified proxy configuration. Run dependency, accessibility, load and threat-model reviews; configure backups and recovery, logging/monitoring and privacy retention policy.
- **Account:** password reset and optional OpenAI tutor now have server-side configurable provider implementations; live SMTP delivery and OpenAI calls require credentials and provider verification. Email confirmation is not yet a release requirement in the local app and must be designed for public account signup. AI requests are opt-in and bounded; local guide and deterministic grading work without external services.
- **Deployment:** local full-stack compose files and CI are included, but Docker images and public hosting require validation on a Docker-enabled host and a real deployment target.
