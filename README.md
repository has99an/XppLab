# XppLab

An interactive X++ learning workspace for Microsoft Dynamics 365 Finance & Operations developers, from programming fundamentals through F&O design concepts.

One monorepo: React/TypeScript, Monaco Editor, ASP.NET Core/.NET 10, EF Core and PostgreSQL. All 263 lessons and 789 exercises are included as reproducible, original curriculum. Code executes in an educational interpreter — **not** Microsoft's X++ compiler or a connected F&O environment.

## Quick start (local)

Requirements: Docker Desktop / Docker Compose v2. Copy `.env.example` to `.env` and replace the example database password. From the repository directory:

```sh
docker compose up --build
```

Open **http://localhost:5173**. The first boot applies the database migrations and seeds the curriculum; allow time for it to complete. Readiness: http://localhost:5080/health/ready. Account data and learning progress persist in the PostgreSQL volume.

These Compose services bind to loopback and use Development mode for local HTTP. Do not expose them directly to the internet.

## Develop without containers

Start PostgreSQL with `docker compose up -d db`. Install .NET 10 SDK and Node.js 22+.

Set `ASPNETCORE_ENVIRONMENT=Development` and
`Xpplab__ConnectionString=Host=localhost;Port=5433;Database=xpplab;Username=xpplab;Password=<your local password>`
as environment variables, then start the backend from the repository root:

```sh
dotnet run --project backend/XppLab.Api --no-launch-profile --urls http://localhost:5080
```

In a second terminal:

```sh
cd frontend
npm ci
npm run dev
```

Vite proxies API requests to the local backend. Register a new learner account or browse the curriculum/playground as a guest.

## Optional integrations

Both are disabled by default; the learning flow does not depend on either.

- **AI tutor**: set server-side `Tutor__Enabled=true`, `Tutor__Model` to an available model, and `OPENAI_API_KEY` (or `Tutor__ApiKey`). The learner must explicitly opt in before a bounded lesson/question/code payload is sent to the OpenAI Responses API. Grading remains deterministic. Provider timeouts fall back to the local guide.
- **Password recovery**: set `Recovery__Enabled=true`, `Recovery__PublicBaseUrl`, `Recovery__SmtpHost`, `Recovery__SmtpPort` (default 587), `Recovery__From`, and SMTP credentials if required. The server uses STARTTLS and one-hour Identity reset tokens. Set the public URL to the actual HTTPS application URL. Test delivery and reset flow on the deployment environment before exposing the service.

Docker Compose forwards the optional variables from the untracked local `.env` file. Do not commit credentials.

## Verify

```sh
dotnet build backend/XppLab.slnx
dotnet test backend/tests/XppLab.Interpreter.Tests
# Point XPPLAB_TEST_CONNECTION at a dedicated PostgreSQL test database.
dotnet test backend/tests/XppLab.Api.IntegrationTests
node tools/generate-content.mjs
dotnet run --project tools/XppLab.ContentTool -- finalize backend/XppLab.Infrastructure/Seed/Data/content.draft.json backend/XppLab.Infrastructure/Seed/Data/content.json
cd frontend
npm ci
npm run build
# With the local API and web running:
npx playwright install chromium
npm run test:e2e
```

Set `XPPLAB_WEB_URL` for a different test URL. Optionally set `CHROMIUM_PATH` to a system Chromium executable.

## Scope and compatibility

- Full learning navigation, exercises, editor, trace, grading, hints, drafts, preferences, mastery, reviews, projects, sandbox and reference.
- Guest can execute code; account required to persist attempts, drafts and progression.
- Fictional data only. Do not enter employer, customer, proprietary or confidential code.
- AOT, extensions, forms and other F&O-specific constructs are labeled design/reading where not supported by the interpreter.
- The local course guide works without any external service. An optional OpenAI tutor and SMTP password recovery are implemented but disabled until configured. No external API or SMTP credentials are included.
- Read [current status](docs/STATUS.md), [quality review](docs/QUALITY-REVIEW.md) and [runtime support](docs/XPP-SUPPORT.md) before treating this as production-ready. GitHub is source hosting; public application deployment requires a separate hosting environment, HTTPS, persistent database and operational hardening.
